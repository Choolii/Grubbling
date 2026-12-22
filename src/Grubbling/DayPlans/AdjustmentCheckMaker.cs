using Grubbling.Planner;
using Grubbling.Prices;

namespace Grubbling.DayPlans;

// Writes down what one lowering really got. Pure: the writer passes in the record, the prices and the lowest guard reading.
// There is no kronor figure here. Grubbling does not know how much power a device saves when it is lowered by one degree,
// so it must not invent a saving. The check shows the price during the lowering against the day's average, which is known.
public static class AdjustmentCheckMaker
{
    public static AdjustmentCheck Make(AdjustmentCheckFacts facts)
    {
        var record = facts.Record;
        // From when the device was really lowered, which may be later than planned. An older record has only the planned start.
        var step = new TimeBlock(record.AppliedUtc ?? record.StepStartUtc, facts.EndedUtc);
        var day = DayBlockOf(record.StepStartUtc, facts.Zone);

        return new AdjustmentCheck
        {
            InstructionId = record.InstructionId,
            EntityId = record.EntityId,
            StepStartUtc = record.StepStartUtc,
            PlannedEndUtc = record.StepEndUtc,
            EndedUtc = facts.EndedUtc,
            AppliedValue = record.AppliedValue!.Value,
            ReturnValue = record.ReturnValue!.Value,
            How = facts.How,
            AveragePrice = AverageOver(facts.Prices, step),
            DayAveragePrice = day is null ? null : AverageOver(facts.Prices, day),
            Unit = facts.Prices.Count == 0 ? null : facts.Unit,
            LowestGuard = facts.LowestGuard,
            DryRun = facts.DryRun
        };
    }

    // Null when the prices do not cover the block, so a gap never shows as a number. An empty block has no average.
    static decimal? AverageOver(List<PriceSlot> prices, TimeBlock block)
    {
        if (block.EndUtc <= block.StartUtc || !PriceCoverage.Covers(prices, block.StartUtc, block.EndUtc))
        {
            return null;
        }

        return PriceAverage.Of(prices, [block]);
    }

    // The local day of a moment, from its midnight to the next one. Null when a midnight does not exist in the zone.
    static TimeBlock? DayBlockOf(DateTimeOffset utc, TimeZoneInfo zone)
    {
        var day = PriceTime.DateOf(utc, zone);
        var start = PriceTime.LocalToUtc(zone, day.ToDateTime(TimeOnly.MinValue));
        var end = PriceTime.LocalToUtc(zone, day.AddDays(1).ToDateTime(TimeOnly.MinValue));
        if (start is null || end is null)
        {
            return null;
        }

        return new TimeBlock(start.Value, end.Value);
    }
}

// What the maker needs for one check. Record is the device's record of the lowering, with both settings. How is the way it
// ended. Prices are the kept prices in the unit, and LowestGuard is the coldest guard reading during the lowering, or null.
public sealed record AdjustmentCheckFacts(
    AdjustmentRecord Record,
    string How,
    DateTimeOffset EndedUtc,
    List<PriceSlot> Prices,
    string? Unit,
    TimeZoneInfo Zone,
    LowestGuardReading? LowestGuard,
    bool DryRun);
