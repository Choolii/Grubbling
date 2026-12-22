using Grubbling.Checks;
using Grubbling.Executor;
using Grubbling.HomeAssistant;
using Grubbling.Planner;
using Xunit;

namespace Grubbling.Tests.Checks;

public sealed class GoalCheckMakerTests
{
    const string InstructionId = "abc12345";
    const string Heater = "switch.water_heater";

    // The window is the whole of 2026-11-05 in UTC, so the hours in the tests are easy to read.
    static readonly DateTimeOffset WindowStart = new(2026, 11, 5, 0, 0, 0, TimeSpan.Zero);
    static readonly DateTimeOffset Deadline = new(2026, 11, 6, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Met_WhenTheDeviceRanTheNeededHours()
    {
        var check = GoalCheckMaker.Make(Facts(history: History(("off", 0), ("on", 2), ("off", 4))));

        Assert.True(check.Met);
        Assert.Equal(2m, check.RanHours);
    }

    [Fact]
    public void NotMet_WhenTheDeviceRanLessThanNeeded()
    {
        var check = GoalCheckMaker.Make(Facts(history: History(("off", 0), ("on", 2), ("off", 3.5m))));

        Assert.False(check.Met);
        Assert.Equal(1.5m, check.RanHours);
    }

    [Fact]
    public void Met_WhenTheRunIsAFewSecondsShort()
    {
        // The planner starts a run a minute late, and states are recorded to the minute, so a run a little short is on time.
        var check = GoalCheckMaker.Make(Facts(history: [State("off", At(0)), State("on", At(2)), State("off", At(4).AddSeconds(-30))]));

        Assert.True(check.Met);
    }

    [Fact]
    public void NotMet_WhenTheRunIsMoreThanOneMinuteShort()
    {
        var check = GoalCheckMaker.Make(Facts(history: [State("off", At(0)), State("on", At(2)), State("off", At(4).AddSeconds(-90))]));

        Assert.False(check.Met);
    }

    [Fact]
    public void AveragePrice_IsTheAverageOverTheTimeItRan_AndBestIsTheCheapestHours()
    {
        // The run is in the expensive hours (0 and 1, at 1.00). The cheapest two hours are 3 (0.20) and 2 (0.40).
        var prices = Day(1.00m, (2, 0.40m), (3, 0.20m));
        var history = History(("off", -1), ("on", 0), ("off", 2));

        var check = GoalCheckMaker.Make(Facts(history: history, prices: prices));

        Assert.Equal(1.00m, check.AveragePrice);
        Assert.Equal(0.30m, check.BestAveragePrice);
    }

    [Fact]
    public void UnknownPrices_GiveNoAverages_ButTheVerdictStillCounts()
    {
        var check = GoalCheckMaker.Make(Facts(history: History(("off", 0), ("on", 2), ("off", 4)), prices: []));

        Assert.True(check.Met);
        Assert.Null(check.AveragePrice);
        Assert.Null(check.BestAveragePrice);
    }

    [Fact]
    public void AveragePrice_IsNull_WhenTheRunHasNoKnownPrice()
    {
        // The prices stop after two hours, so the run at 02:00 to 04:00 has no price.
        var prices = Hourly(0.50m, 0.50m);

        var check = GoalCheckMaker.Make(Facts(history: History(("off", 0), ("on", 2), ("off", 4)), prices: prices));

        Assert.Null(check.AveragePrice);
        Assert.Null(check.BestAveragePrice);
    }

    [Fact]
    public void NoRun_HasNoAveragePrice()
    {
        var check = GoalCheckMaker.Make(Facts(history: History(("off", 0)), prices: Hourly(0.50m)));

        Assert.Null(check.AveragePrice);
        Assert.False(check.Met);
    }

    [Fact]
    public void Failures_CountOnlyFailedEntriesOfThisGoalInsideTheWindow()
    {
        var entries = new List<LogEntry>
        {
            Entry(LogKinds.Failed, InstructionId, Deadline.AddHours(-1)),
            Entry(LogKinds.Failed, InstructionId, WindowStart.AddHours(-1)),
            Entry(LogKinds.Failed, "other", Deadline.AddHours(-1)),
            Entry(LogKinds.Ran, InstructionId, Deadline.AddHours(-1))
        };

        var check = GoalCheckMaker.Make(Facts(entries: entries));

        Assert.Equal(1, check.Failures);
    }

    [Fact]
    public void Overridden_IsTrueWhenTheDeviceWasChangedByHandInsideTheWindow()
    {
        var inside = new List<LogEntry> { Entry(LogKinds.Override, InstructionId, Deadline.AddHours(-3), Heater) };
        var before = new List<LogEntry> { Entry(LogKinds.Override, InstructionId, WindowStart.AddHours(-3), Heater) };
        var otherDevice = new List<LogEntry> { Entry(LogKinds.Override, InstructionId, Deadline.AddHours(-3), "switch.floor_heat") };

        Assert.True(GoalCheckMaker.Make(Facts(entries: inside)).Overridden);
        Assert.False(GoalCheckMaker.Make(Facts(entries: before)).Overridden);
        Assert.False(GoalCheckMaker.Make(Facts(entries: otherDevice)).Overridden);
    }

    [Fact]
    public void DryRun_IsWrittenFromTheFacts()
    {
        var check = GoalCheckMaker.Make(Facts(dryRun: true));

        Assert.True(check.DryRun);
    }

    [Fact]
    public void Cost_IsRanHoursTimesPowerTimesAveragePrice_WhenThePowerIsKnown()
    {
        // Two hours ran at 0.50 on average, by a device that draws 1.5 kW: 2 x 1.5 x 0.50.
        var history = History(("off", 0), ("on", 2), ("off", 4));

        var check = GoalCheckMaker.Make(Facts(history: history, prices: Day(0.50m), powerKw: 1.5m));

        Assert.Equal(1.50m, check.Cost);
    }

    [Fact]
    public void Cost_IsNull_WhenThePowerIsNotSet()
    {
        var history = History(("off", 0), ("on", 2), ("off", 4));

        var check = GoalCheckMaker.Make(Facts(history: history, prices: Day(0.50m), powerKw: null));

        Assert.NotNull(check.AveragePrice);
        Assert.Null(check.Cost);
    }

    [Fact]
    public void Cost_IsNull_WhenTheUnitIsNotPerKilowattHour()
    {
        // A plain "SEK" cannot be turned into money from a draw, so no cost is shown.
        var history = History(("off", 0), ("on", 2), ("off", 4));

        var check = GoalCheckMaker.Make(Facts(history: history, prices: Day(0.50m), powerKw: 1.5m, unit: "SEK"));

        Assert.NotNull(check.AveragePrice);
        Assert.Null(check.Cost);
    }

    [Fact]
    public void Cost_IsNull_WhenTheRunHasNoKnownPrice()
    {
        var history = History(("off", 0), ("on", 2), ("off", 4));

        var check = GoalCheckMaker.Make(Facts(history: history, prices: [], powerKw: 1.5m));

        Assert.Null(check.Cost);
    }

    [Fact]
    public void OneRun_IsMetByOneUnbrokenRun_AndReadsItsLongestRun()
    {
        var history = History(("off", 0), ("on", 2), ("off", 4));

        var check = GoalCheckMaker.Make(Facts(history: history, oneRun: true));

        Assert.True(check.Met);
        Assert.True(check.OneRun);
        Assert.Equal(2m, check.LongestRunHours);
        Assert.Equal(1, check.RunCount);
    }

    [Fact]
    public void OneRun_IsNotMet_WhenTheRunWasSplit_EvenIfTheHoursAddUp()
    {
        // Two runs of one hour make two hours in total, but no single run reached the two hours the program needs.
        var history = History(("on", 0), ("off", 1), ("on", 1.5m), ("off", 2.5m));

        var check = GoalCheckMaker.Make(Facts(history: history, oneRun: true));

        Assert.False(check.Met);
        Assert.Equal(2m, check.RanHours);
        Assert.Equal(1m, check.LongestRunHours);
        Assert.Equal(2, check.RunCount);
    }

    [Fact]
    public void WithoutOneRun_TheHoursThatAddUpAreMet_AsBefore()
    {
        var history = History(("on", 0), ("off", 1), ("on", 1.5m), ("off", 2.5m));

        var check = GoalCheckMaker.Make(Facts(history: history));

        Assert.True(check.Met);
        Assert.False(check.OneRun);
    }

    [Fact]
    public void WindowAveragePrice_IsTheAverageOfTheWholeWindow()
    {
        // 22 hours at 1.20 and 2 hours at 0.60: (22 x 1.20 + 2 x 0.60) / 24 = 1.15.
        var prices = Day(1.20m, (2, 0.60m), (3, 0.60m));
        var history = History(("off", 0), ("on", 2), ("off", 4));

        var check = GoalCheckMaker.Make(Facts(history: history, prices: prices));

        Assert.Equal(1.15m, check.WindowAveragePrice);
    }

    [Fact]
    public void Saved_IsTheWindowAverageMinusThePaidAverage_TimesHoursAndDraw()
    {
        // Paid 0.60 for two hours by a 1.5 kW device, when the window averages 1.15: (1.15 - 0.60) x 2 x 1.5 = 1.65.
        var prices = Day(1.20m, (2, 0.60m), (3, 0.60m));
        var history = History(("off", 0), ("on", 2), ("off", 4));

        var check = GoalCheckMaker.Make(Facts(history: history, prices: prices, powerKw: 1.5m));

        Assert.Equal(1.65m, check.Saved);
    }

    [Fact]
    public void Saved_IsNull_WithoutPowerKw()
    {
        var prices = Day(1.20m, (2, 0.60m), (3, 0.60m));
        var history = History(("off", 0), ("on", 2), ("off", 4));

        var check = GoalCheckMaker.Make(Facts(history: history, prices: prices, powerKw: null));

        Assert.NotNull(check.WindowAveragePrice);
        Assert.Null(check.Saved);
    }

    [Fact]
    public void Saved_IsNull_WhenTheWindowHasGapsInItsPrices()
    {
        // The run is covered by prices, but the window is not, so there is no average to measure the saving against.
        var prices = Hourly(0.60m, 0.60m, 0.60m, 0.60m, 0.60m);
        var history = History(("off", 0), ("on", 2), ("off", 4));

        var check = GoalCheckMaker.Make(Facts(history: history, prices: prices, powerKw: 1.5m));

        Assert.NotNull(check.AveragePrice);
        Assert.Null(check.WindowAveragePrice);
        Assert.Null(check.Saved);
    }

    static GoalCheckFacts Facts(
        List<EntityState>? history = null,
        List<PriceSlot>? prices = null,
        List<LogEntry>? entries = null,
        bool dryRun = false,
        decimal? powerKw = null,
        string unit = "SEK/kWh",
        bool oneRun = false)
    {
        return new GoalCheckFacts(
            InstructionId: InstructionId,
            EntityId: Heater,
            NeededHours: 2m,
            OneRun: oneRun,
            Window: new GoalWindow(Deadline, WindowStart),
            History: history ?? [],
            Prices: prices ?? [],
            CountsSun: false,
            Unit: unit,
            PowerKw: powerKw,
            Entries: entries ?? [],
            DryRun: dryRun,
            CheckedUtc: Deadline.AddMinutes(10));
    }

    // A time on the test day, in hours from midnight UTC.
    static DateTimeOffset At(decimal hours)
    {
        return WindowStart.AddMinutes((double)(hours * 60));
    }

    static EntityState State(string state, DateTimeOffset changed)
    {
        return new EntityState { EntityId = Heater, State = state, LastChanged = changed };
    }

    // The history of the heater: each state with its hour from midnight, oldest first.
    static List<EntityState> History(params (string State, decimal Hour)[] changes)
    {
        return changes.Select(change => State(change.State, At(change.Hour))).ToList();
    }

    // A whole day of hourly prices, from midnight. Every hour costs fill, except the hours that are named.
    static List<PriceSlot> Day(decimal fill, params (int Hour, decimal Price)[] changes)
    {
        var prices = Enumerable.Repeat(fill, 24).ToArray();
        foreach (var (hour, price) in changes)
        {
            prices[hour] = price;
        }

        return Hourly(prices);
    }

    // One hourly slot for each price, starting at midnight.
    static List<PriceSlot> Hourly(params decimal[] prices)
    {
        return prices
            .Select((price, hour) => new PriceSlot(WindowStart.AddHours(hour), WindowStart.AddHours(hour + 1), price))
            .ToList();
    }

    static LogEntry Entry(string kind, string instructionId, DateTimeOffset time, string? entityId = null)
    {
        return new LogEntry
        {
            TimeUtc = time,
            Kind = kind,
            InstructionId = instructionId,
            EntityId = entityId ?? Heater,
            Message = kind
        };
    }
}
