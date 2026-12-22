using Grubbling.Executor;
using Grubbling.Planner;

namespace Grubbling.Checks;

// Writes down what one deadline really got. Pure: the runner passes in the history, the prices and the log.
public static class GoalCheckMaker
{
    // One minute, in hours. The planner starts a run one minute after it plans it, and Home Assistant records states to
    // the minute. A run that comes up a minute short was on time, so it still counts as met.
    public const decimal Tolerance = 1m / 60m;

    public static GoalCheck Make(GoalCheckFacts facts)
    {
        var window = facts.Window;
        var blocks = OnTime.RunningBlocks(facts.History, window.StartUtc, window.DeadlineUtc);
        var ranHours = OnTime.HoursOf(blocks);
        var longestHours = LongestHours(blocks);
        var averagePrice = AverageWhileRan(facts.Prices, blocks);
        var windowAverage = WindowAverage(facts.Prices, window);

        return new GoalCheck
        {
            InstructionId = facts.InstructionId,
            EntityId = facts.EntityId,
            DeadlineUtc = window.DeadlineUtc,
            WindowStartUtc = window.StartUtc,
            NeededHours = facts.NeededHours,
            RanHours = ranHours,
            Met = MetBy(facts, ranHours, longestHours),
            OneRun = facts.OneRun,
            LongestRunHours = longestHours,
            RunCount = blocks.Count,
            AveragePrice = averagePrice,
            BestAveragePrice = BestAverage(facts.Prices, window, facts.NeededHours),
            WindowAveragePrice = windowAverage,
            CountsSun = facts.CountsSun,
            Unit = facts.Unit,
            Cost = RunCost.Of(ranHours, averagePrice, facts.PowerKw, facts.Unit),
            Saved = RunSaving.Of(ranHours, averagePrice, windowAverage, facts.PowerKw, facts.Unit),
            DryRun = facts.DryRun,
            Failures = CountFailures(facts),
            Overridden = IsOverridden(facts),
            CheckedUtc = facts.CheckedUtc
        };
    }

    // A OneRun goal is met only by one unbroken run of the needed hours, so several short runs that add up do not count.
    // Any other goal counts the hours that added up.
    static bool MetBy(GoalCheckFacts facts, decimal ranHours, decimal longestHours)
    {
        var counted = facts.OneRun ? longestHours : ranHours;
        return counted >= facts.NeededHours - Tolerance;
    }

    // The longest single run in hours, or zero when the device did not run.
    static decimal LongestHours(List<TimeBlock> blocks)
    {
        return blocks.Select(block => OnTime.HoursOf([block])).DefaultIfEmpty(0m).Max();
    }

    // Null when the device did not run, or when a part of its run has no known price.
    static decimal? AverageWhileRan(List<PriceSlot> prices, List<TimeBlock> blocks)
    {
        if (blocks.Count == 0)
        {
            return null;
        }

        if (!blocks.All(block => PriceCoverage.Covers(prices, block.StartUtc, block.EndUtc)))
        {
            return null;
        }

        return PriceAverage.Of(prices, blocks);
    }

    // The cheapest hours the planner would pick in the window. Null when the window has no known prices throughout.
    static decimal? BestAverage(List<PriceSlot> prices, GoalWindow window, decimal neededHours)
    {
        if (!PriceCoverage.Covers(prices, window.StartUtc, window.DeadlineUtc))
        {
            return null;
        }

        var cheapest = CheapestTime.Pick(prices, window.StartUtc, window.DeadlineUtc, TimeSpan.FromHours((double)neededHours));
        if (cheapest.Count == 0)
        {
            return null;
        }

        return PriceAverage.Of(prices, cheapest);
    }

    // The average of the whole window. Null when the window has gaps in its prices. It is what the same run would have
    // cost at an average time in the window, so the saving is measured against it.
    static decimal? WindowAverage(List<PriceSlot> prices, GoalWindow window)
    {
        if (!PriceCoverage.Covers(prices, window.StartUtc, window.DeadlineUtc))
        {
            return null;
        }

        return PriceAverage.Of(prices, [new TimeBlock(window.StartUtc, window.DeadlineUtc)]);
    }

    static int CountFailures(GoalCheckFacts facts)
    {
        return facts.Entries.Count(entry =>
            entry.Kind == LogKinds.Failed
            && entry.InstructionId == facts.InstructionId
            && IsInWindow(entry, facts.Window));
    }

    // The override is the device's, not the goal's, so the device is what is matched.
    static bool IsOverridden(GoalCheckFacts facts)
    {
        return facts.Entries.Any(entry =>
            entry.Kind == LogKinds.Override
            && entry.EntityId == facts.EntityId
            && IsInWindow(entry, facts.Window));
    }

    static bool IsInWindow(LogEntry entry, GoalWindow window)
    {
        return entry.TimeUtc >= window.StartUtc && entry.TimeUtc <= window.DeadlineUtc;
    }
}
