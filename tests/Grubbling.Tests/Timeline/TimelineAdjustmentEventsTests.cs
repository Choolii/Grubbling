using Grubbling.DayPlans;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Grubbling.Timeline;
using Xunit;

namespace Grubbling.Tests.Timeline;

// A finished lowering on the timeline: its title says how it ended, its tint says whether it was good, and its why says
// what the price was and how cold the guard got. Local times are in Europe/Stockholm, one hour ahead in November.
public sealed class TimelineAdjustmentEventsTests
{
    static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");

    static readonly Dictionary<string, string?> Names = new() { ["climate.heat_pump"] = "Heat pump" };

    [Fact]
    public void ARestoredLowering_IsOver_AndGood_WhenTheColdestReadingStayedAboveTheGuard()
    {
        var item = One(Check(AdjustmentHow.Restored, lowest: 20.2m), guardBelow: 19m);

        Assert.Equal("Lowering over: Heat pump 18 °C, 12:00–13:01", item.Title);
        Assert.Equal(TimelineTypes.Check, item.Type);
        Assert.Equal(TimelineTints.Good, item.Tint);
        Assert.Equal(LocalAt(13, 1), item.TimeUtc);
    }

    [Fact]
    public void AnEndedEarlyLowering_IsBad()
    {
        var item = One(Check(AdjustmentHow.EndedEarly, endedLocal: (12, 20), lowest: 18.5m), guardBelow: 19m);

        Assert.Equal("Lowering ended early: Heat pump 18 °C, 12:00–12:20", item.Title);
        Assert.Equal(TimelineTints.Bad, item.Tint);
    }

    [Fact]
    public void AManualLowering_IsLeftToTheUser_AndNeutral()
    {
        var item = One(Check(AdjustmentHow.Manual, lowest: 20.2m), guardBelow: 19m);

        Assert.Equal("Lowering left to you: Heat pump 18 °C, 12:00–13:01", item.Title);
        Assert.Equal(TimelineTints.Neutral, item.Tint);
    }

    [Fact]
    public void ARestoredLowering_WhoseColdestReadingWentUnderTheGuard_IsBad()
    {
        var item = One(Check(AdjustmentHow.Restored, lowest: 18.5m), guardBelow: 19m);

        Assert.Equal(TimelineTints.Bad, item.Tint);
    }

    [Fact]
    public void ARestoredLowering_WithNoReadingOrNoGuard_IsNeutral()
    {
        Assert.Equal(TimelineTints.Neutral, One(Check(AdjustmentHow.Restored, lowest: null), guardBelow: 19m).Tint);
        Assert.Equal(TimelineTints.Neutral, One(Check(AdjustmentHow.Restored, lowest: 20m), guardBelow: null).Tint);
    }

    [Fact]
    public void TheWhy_NamesThePriceAgainstTheDayAndTheColdestReading()
    {
        var item = One(Check(AdjustmentHow.Restored, average: 1.55m, day: 1.20m, lowest: 20.2m), guardBelow: 19m);

        Assert.Equal("Price 1.55 SEK/kWh during the lowering, 1.20 over the day. Coldest: Living room 20.2 °C.", item.Why);
    }

    [Fact]
    public void TheWhy_LeavesOutAPartThatIsNotKnown()
    {
        var onlyPrice = One(Check(AdjustmentHow.Restored, average: 1.55m, day: null, lowest: null), guardBelow: 19m);
        var onlyDay = One(Check(AdjustmentHow.Restored, average: null, day: 1.20m, lowest: null), guardBelow: 19m);
        var onlyColdest = One(Check(AdjustmentHow.Restored, average: null, day: null, lowest: 20.2m), guardBelow: 19m);

        Assert.Equal("Price 1.55 SEK/kWh during the lowering.", onlyPrice.Why);
        Assert.Equal("Price 1.20 SEK/kWh over the day.", onlyDay.Why);
        Assert.Equal("Coldest: Living room 20.2 °C.", onlyColdest.Why);
    }

    [Fact]
    public void TheLine_IsWrittenAsTextForTheReviewToRead()
    {
        var events = TimelineAdjustmentEvents.From(
            [Check(AdjustmentHow.Restored, average: 1.55m, day: 1.20m, lowest: 20.2m)],
            [Adjustable()],
            Zone,
            Names);

        var text = TimelineText.Build(null, events, Zone, TimelineText.ReviewLimit);

        Assert.Equal(
            "13:01 [check] Lowering over: Heat pump 18 °C, 12:00–13:01 — Price 1.55 SEK/kWh during the lowering, 1.20 over the day. Coldest: Living room 20.2 °C.",
            text);
    }

    static TimelineEvent One(AdjustmentCheck check, decimal? guardBelow)
    {
        return Assert.Single(TimelineAdjustmentEvents.From([check], [Adjustable(guardBelow)], Zone, Names));
    }

    static Instruction Adjustable(decimal? guardBelow = 19m)
    {
        return new Instruction
        {
            Id = "abc12345",
            Summary = "Heat pump low when expensive",
            Text = "Keep the heat pump low when it is expensive",
            Adjustment = new Adjustment
            {
                EntityId = "climate.heat_pump",
                MinValue = 17,
                MaxValue = 21,
                GuardSensorIds = ["sensor.vardagsrum"],
                GuardBelow = guardBelow,
                Intent = "Save money"
            }
        };
    }

    // A lowering to 18 °C that started at 12:00 local. It ended at 13:01 unless endedLocal says otherwise.
    static AdjustmentCheck Check(
        string how,
        (int Hour, int Minute)? endedLocal = null,
        decimal? average = null,
        decimal? day = null,
        decimal? lowest = null)
    {
        var (hour, minute) = endedLocal ?? (13, 1);
        return new AdjustmentCheck
        {
            InstructionId = "abc12345",
            EntityId = "climate.heat_pump",
            StepStartUtc = LocalAt(12, 0),
            PlannedEndUtc = LocalAt(13, 0),
            EndedUtc = LocalAt(hour, minute),
            AppliedValue = 18m,
            ReturnValue = 20m,
            How = how,
            AveragePrice = average,
            DayAveragePrice = day,
            Unit = average is null && day is null ? null : "SEK/kWh",
            LowestGuard = lowest is null ? null : new LowestGuardReading("Living room", lowest.Value),
            DryRun = false
        };
    }

    // A moment on 6 November at the given local time, in UTC.
    static DateTimeOffset LocalAt(int hour, int minute)
    {
        return new DateTimeOffset(2026, 11, 6, hour, minute, 0, TimeSpan.FromHours(1)).ToUniversalTime();
    }
}
