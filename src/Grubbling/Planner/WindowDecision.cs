using Grubbling.Executor;
using Grubbling.Solar;

namespace Grubbling.Planner;

// Decides what one window gets: the blocks in which the device runs, and the line the user reads about it.
// Pure: the caller passes in the window, the time the device still needs, and the context of the plan.
public static class WindowDecision
{
    // Tomorrow's prices can come late, around 13:15. The planner waits for prices only while more than this is left,
    // so a late price never makes it miss the deadline.
    public static readonly TimeSpan WaitMargin = TimeSpan.FromHours(1);

    // Planning never starts sooner than this from now. A block that starts exactly then covers the first minute, so a
    // device that is on and planned to keep running gets no off and on blip.
    public static readonly TimeSpan Lead = TimeSpan.FromMinutes(1);

    public static WindowChoice Decide(GoalWindow window, TimeSpan need, PlanContext context)
    {
        var time = PlanText.DayAndTime(window.DeadlineUtc, context.Zone);
        var facts = WindowFacts.Start(window, need, context);
        if (need <= TimeSpan.Zero)
        {
            return Nothing(PlanText.AlreadyRan(context.Name, time), facts);
        }

        var from = Times.Later(window.StartUtc, context.NowUtc + Lead);
        if (window.DeadlineUtc <= from)
        {
            return Nothing(PlanText.NoTimeLeft(context.Name, time), facts);
        }

        if (context.Prices is not { } prices)
        {
            var noSensor = PlanText.NoSensor(context.Name, time);
            return Urgent(window, need, from, context, time, noSensor, [.. facts, WindowFacts.Prices("no price sensor")]);
        }

        if (PriceCoverage.Covers(prices.Slots, from, window.DeadlineUtc))
        {
            return Cheapest(window, need, from, prices, context, time, facts);
        }

        if (window.DeadlineUtc - context.NowUtc <= need + WaitMargin)
        {
            var noPrices = PlanText.NoPrices(context.Name, time);
            return Urgent(window, need, from, context, time, noPrices, [.. facts, WindowFacts.Prices("no prices yet")]);
        }

        return Waiting(window, need, context, time, facts);
    }

    static WindowChoice Nothing(string line, List<LogDetail> facts)
    {
        return new WindowChoice(line, [], null, facts);
    }

    // The cheapest time that adds up to the need, inside the part of the window that is still ahead. A OneRun goal gets
    // one unbroken run instead. When no such run fits, it gets the fallback: one run right before the deadline.
    static WindowChoice Cheapest(
        GoalWindow window,
        TimeSpan need,
        DateTimeOffset from,
        PriceList prices,
        PlanContext context,
        string time,
        List<LogDetail> facts)
    {
        var slots = SolarPrices.Of(prices.Slots, context.Power);
        var free = PowerLimit.FreeSlots(slots, context.Power);
        var picked = Pick(free, window, need, from, context);

        // The deadline matters more than the limit. When more of the need fits without the limit, it is left out and the
        // line says so.
        var unlimited = Pick(slots, window, need, from, context);
        var overLimit = TotalLength(unlimited) > TotalLength(picked);
        if (overLimit)
        {
            picked = unlimited;
        }

        if (picked.Count == 0 && context.OneRun)
        {
            var noRun = PlanText.NoRunInTime(context.Name, time);
            return Urgent(window, need, from, context, time, noRun, facts);
        }

        var average = PriceAverage.Of(slots, picked);
        var wholeWindow = new List<TimeBlock> { new(from, window.DeadlineUtc) };
        var windowAverage = PriceAverage.Of(slots, wholeWindow);
        var line = PlanText.Cheapest(context.Name, TotalLength(picked), time, average, windowAverage, prices.Unit);

        // The sun changed a price in this window, so the averages are not the grid's.
        if (windowAverage != PriceAverage.Of(prices.Slots, wholeWindow))
        {
            line += PlanText.WithSun;
        }

        if (overLimit)
        {
            line += PlanText.OverLimit;
        }

        var blocks = picked.Select(block => new PlannedBlock(block.StartUtc, block.EndUtc, line)).ToList();
        var details = facts.Concat(WindowFacts.Chosen(picked, context.Zone))
            .Append(WindowFacts.Average(average, windowAverage, prices.Unit))
            .ToList();

        return new WindowChoice(line, blocks, null, details);
    }

    static List<TimeBlock> Pick(List<PriceSlot> slots, GoalWindow window, TimeSpan need, DateTimeOffset from, PlanContext context)
    {
        return context.OneRun
            ? CheapestTime.PickOneRun(slots, from, window.DeadlineUtc, need)
            : CheapestTime.Pick(slots, from, window.DeadlineUtc, need);
    }

    // Without prices there is no cheapest time to pick, so the run goes right before the deadline, when the device is
    // needed. The run starts later than "from" only when the window is shorter than the need.
    static WindowChoice Urgent(
        GoalWindow window,
        TimeSpan need,
        DateTimeOffset from,
        PlanContext context,
        string time,
        string reason,
        List<LogDetail> facts)
    {
        var start = Times.Later(from, window.DeadlineUtc - need);
        if (!context.OneRun)
        {
            var block = new PlannedBlock(start, window.DeadlineUtc, reason);
            var chosen = WindowFacts.Chosen([new TimeBlock(start, window.DeadlineUtc)], context.Zone);
            return new WindowChoice(reason, [block], null, facts.Concat(chosen).ToList());
        }

        // A OneRun program is never cut short. With less time than it needs, it starts now and runs whole, so it finishes
        // after the deadline, and the line says so plainly.
        var end = start + need;
        var line = end > window.DeadlineUtc
            ? PlanText.LateOneRun(context.Name, time, PlanText.Clock(start, context.Zone), PlanText.Clock(end, context.Zone))
            : reason;

        var oneRunChosen = WindowFacts.Chosen([new TimeBlock(start, end)], context.Zone);
        return new WindowChoice(line, [new PlannedBlock(start, end, line)], null, facts.Concat(oneRunChosen).ToList());
    }

    // Prices for this window are not out yet and there is still time, so nothing is planned here. The planner looks
    // again when the wait is over, because from then on the fallback must start.
    static WindowChoice Waiting(GoalWindow window, TimeSpan need, PlanContext context, string time, List<LogDetail> facts)
    {
        var line = PlanText.Waiting(context.Name, time);
        var retryAt = window.DeadlineUtc - need - WaitMargin;
        return new WindowChoice(line, [], retryAt, [.. facts, WindowFacts.Prices("waiting for prices")]);
    }

    static TimeSpan TotalLength(List<TimeBlock> blocks)
    {
        return TimeSpan.FromMinutes(blocks.Sum(block => (block.EndUtc - block.StartUtc).TotalMinutes));
    }
}
