using Grubbling.DayPlans;
using Grubbling.Planner;
using Xunit;

namespace Grubbling.Tests.DayPlans;

public sealed class AdjustmentCheckMakerTests
{
    static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");
    static readonly DateTimeOffset Start = new(2026, 11, 6, 11, 0, 0, TimeSpan.Zero);

    // The device was lowered half an hour late, so the price is the one the device really lived with.
    [Fact]
    public void ThePrice_IsReadFromWhenTheDeviceWasReallyLowered()
    {
        var prices = new List<PriceSlot>
        {
            new(Start, Start.AddMinutes(30), 1m),
            new(Start.AddMinutes(30), Start.AddHours(1), 2m)
        };

        var check = AdjustmentCheckMaker.Make(Facts(Record(appliedUtc: Start.AddMinutes(30)), prices));

        Assert.Equal(2m, check.AveragePrice);
    }

    // A record from before AppliedUtc was kept falls back to the planned start.
    [Fact]
    public void ThePrice_FallsBackToThePlannedStart_WhenNoAppliedTimeIsKept()
    {
        var prices = new List<PriceSlot>
        {
            new(Start, Start.AddMinutes(30), 1m),
            new(Start.AddMinutes(30), Start.AddHours(1), 2m)
        };

        var check = AdjustmentCheckMaker.Make(Facts(Record(appliedUtc: null), prices));

        Assert.Equal(1.5m, check.AveragePrice);
    }

    [Fact]
    public void NoPrices_MeansNoAveragesAndNoUnit()
    {
        var check = AdjustmentCheckMaker.Make(Facts(Record(appliedUtc: null), []));

        Assert.Null(check.AveragePrice);
        Assert.Null(check.DayAveragePrice);
        Assert.Null(check.Unit);
    }

    static AdjustmentRecord Record(DateTimeOffset? appliedUtc)
    {
        return new AdjustmentRecord
        {
            InstructionId = "abc",
            EntityId = "climate.heat_pump",
            StepStartUtc = Start,
            StepEndUtc = Start.AddHours(1),
            AppliedValue = 18m,
            AppliedUtc = appliedUtc,
            ReturnValue = 21m
        };
    }

    static AdjustmentCheckFacts Facts(AdjustmentRecord record, List<PriceSlot> prices)
    {
        return new AdjustmentCheckFacts(record, AdjustmentHow.Restored, Start.AddHours(1), prices, "SEK/kWh", Zone, null, false);
    }
}
