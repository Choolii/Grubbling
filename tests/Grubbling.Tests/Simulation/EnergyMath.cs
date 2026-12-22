using Grubbling.Planner;

namespace Grubbling.Tests.Simulation;

// The money side of a run, worked out from the runs and the prices. The cheapest hours are picked here, not by the
// planner's CheapestTime, so a planner mistake cannot hide behind the same code.
public static class EnergyMath
{
    // What the runs cost in [fromUtc, toUtc): each slot's price, for the hours the device was on in that slot.
    public static decimal PaidFor(List<RunPeriod> runs, List<PriceSlot> slots, DateTimeOffset fromUtc, DateTimeOffset toUtc)
    {
        decimal paid = 0;
        foreach (var slot in slots)
        {
            var start = slot.StartUtc > fromUtc ? slot.StartUtc : fromUtc;
            var end = slot.EndUtc < toUtc ? slot.EndUtc : toUtc;
            if (end <= start)
            {
                continue;
            }

            paid += RunPeriods.HoursIn(runs, start, end) * slot.Price;
        }

        return paid;
    }

    // What the given number of hours would cost if they were the cheapest hours in [fromUtc, toUtc). Cheapest first,
    // and an earlier slot wins a tie. Hours that the slots do not cover are not priced, so the caller must ask for
    // no more hours than the slots have.
    public static decimal CheapestCost(List<PriceSlot> slots, DateTimeOffset fromUtc, DateTimeOffset toUtc, decimal hours)
    {
        var remaining = hours;
        decimal cost = 0;

        foreach (var slot in slots.OrderBy(item => item.Price).ThenBy(item => item.StartUtc))
        {
            if (remaining <= 0)
            {
                break;
            }

            var start = slot.StartUtc > fromUtc ? slot.StartUtc : fromUtc;
            var end = slot.EndUtc < toUtc ? slot.EndUtc : toUtc;
            var available = end > start ? RunPeriods.HoursOf(end - start) : 0;
            var taken = Math.Min(available, remaining);

            cost += taken * slot.Price;
            remaining -= taken;
        }

        return cost;
    }

    // The cheapest single run of the given hours in [fromUtc, toUtc), as a cost. Every whole minute is tried as a start,
    // and a run must be priced all the way through. The prices here change on the hour and the runs are whole minutes,
    // so a minute grid finds the cheapest start. It is kept apart from the planner's CheapestRun, so a planner mistake
    // cannot hide behind the same code. Null when no priced run that long fits.
    public static decimal? CheapestSingleRunCost(List<PriceSlot> slots, DateTimeOffset fromUtc, DateTimeOffset toUtc, decimal hours)
    {
        var length = TimeSpan.FromMinutes((double)(hours * 60));
        decimal? cheapest = null;

        for (var start = fromUtc; start + length <= toUtc; start = start.AddMinutes(1))
        {
            var end = start + length;
            if (!IsPriced(slots, start, end))
            {
                continue;
            }

            var cost = CostOf(slots, start, end);
            if (cheapest is null || cost < cheapest)
            {
                cheapest = cost;
            }
        }

        return cheapest;
    }

    // True when the slots cover every minute of [start, end). Slots do not overlap, so their overlaps add up to the length
    // only when nothing is missing.
    static bool IsPriced(List<PriceSlot> slots, DateTimeOffset start, DateTimeOffset end)
    {
        var covered = TimeSpan.Zero;
        foreach (var slot in slots)
        {
            covered += OverlapOf(slot, start, end);
        }

        return covered == end - start;
    }

    static decimal CostOf(List<PriceSlot> slots, DateTimeOffset start, DateTimeOffset end)
    {
        decimal cost = 0;
        foreach (var slot in slots)
        {
            cost += RunPeriods.HoursOf(OverlapOf(slot, start, end)) * slot.Price;
        }

        return cost;
    }

    static TimeSpan OverlapOf(PriceSlot slot, DateTimeOffset start, DateTimeOffset end)
    {
        var from = slot.StartUtc > start ? slot.StartUtc : start;
        var to = slot.EndUtc < end ? slot.EndUtc : end;
        return to > from ? to - from : TimeSpan.Zero;
    }
}
