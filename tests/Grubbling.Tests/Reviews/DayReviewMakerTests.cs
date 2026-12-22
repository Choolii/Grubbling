using Grubbling.Checks;
using Grubbling.DayPlans;
using Grubbling.Executor;
using Grubbling.Reviews;
using Grubbling.Rules;
using Grubbling.Switches;
using Xunit;

namespace Grubbling.Tests.Reviews;

// The facts of one day, from what is stored. Local days are in the home's zone, Europe/Stockholm, one hour ahead in November.
public sealed class DayReviewMakerTests
{
    static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");
    static readonly DateOnly Friday = new(2026, 11, 6);
    static readonly DateTimeOffset Now = new(2026, 11, 6, 0, 30, 0, TimeSpan.Zero);

    [Fact]
    public void Goals_AreOnTheLocalDayTheirDeadlineFallsOn_AroundMidnight()
    {
        // 23:30 local on 5 November is 22:30 UTC, so it is still the 5th. 00:30 local on 6 November is 23:30 UTC on the 5th.
        var lateOnThursday = Check(deadline: new DateTimeOffset(2026, 11, 5, 22, 30, 0, TimeSpan.Zero), ranHours: 1m);
        var justAfterMidnight = Check(deadline: new DateTimeOffset(2026, 11, 5, 23, 30, 0, TimeSpan.Zero), ranHours: 3m);

        var review = DayReviewMaker.Make(Friday, Zone, Sources(checks: [lateOnThursday, justAfterMidnight]), Now);

        Assert.Equal(3m, Assert.Single(review.Goals).RanHours);
    }

    [Fact]
    public void Rules_AreOnTheLocalDayTheyFired_AroundMidnight()
    {
        var beforeMidnight = Run(new DateTimeOffset(2026, 11, 5, 22, 59, 0, TimeSpan.Zero));
        var afterMidnight = Run(new DateTimeOffset(2026, 11, 5, 23, 0, 0, TimeSpan.Zero));

        var review = DayReviewMaker.Make(Friday, Zone, Sources(runs: [beforeMidnight, afterMidnight]), Now);

        Assert.Equal(afterMidnight.FiredUtc, Assert.Single(review.Rules).FiredUtc);
    }

    [Fact]
    public void Rules_CarryTheSummaryOfTheirInstruction()
    {
        var run = Run(new DateTimeOffset(2026, 11, 6, 5, 30, 0, TimeSpan.Zero));
        var instruction = new Instruction { Id = "abc12345", Summary = "Floor heat on at 06:30." };

        var review = DayReviewMaker.Make(Friday, Zone, Sources(runs: [run], instructions: [instruction]), Now);

        Assert.Equal("Floor heat on at 06:30.", Assert.Single(review.Rules).Summary);
    }

    [Fact]
    public void Goals_CarryTheDeviceNameWhenItIsKnown()
    {
        var check = Check(deadline: new DateTimeOffset(2026, 11, 6, 5, 30, 0, TimeSpan.Zero));
        var names = new Dictionary<string, string?> { [check.EntityId] = "Water heater" };

        var review = DayReviewMaker.Make(Friday, Zone, Sources(checks: [check], names: names), Now);

        Assert.Equal("Water heater", Assert.Single(review.Goals).Name);
    }

    [Fact]
    public void ManualChanges_CountOnlyTheOverridesOfThatDay_PerDevice()
    {
        var entries = new List<LogEntry>
        {
            Override("switch.floor_heat", new DateTimeOffset(2026, 11, 6, 8, 0, 0, TimeSpan.Zero)),
            Override("switch.floor_heat", new DateTimeOffset(2026, 11, 6, 9, 0, 0, TimeSpan.Zero)),
            Override("switch.water_heater", new DateTimeOffset(2026, 11, 6, 9, 0, 0, TimeSpan.Zero)),
            Override("switch.floor_heat", new DateTimeOffset(2026, 11, 7, 9, 0, 0, TimeSpan.Zero))
        };

        var review = DayReviewMaker.Make(Friday, Zone, Sources(entries: entries), Now);

        Assert.Equal(2, review.ManualChanges["switch.floor_heat"]);
        Assert.Equal(1, review.ManualChanges["switch.water_heater"]);
        Assert.Equal(2, review.ManualChanges.Count);
    }

    [Fact]
    public void Problems_AreTheWarningsAndFailuresOfTheDay_MergedByText()
    {
        var at = new DateTimeOffset(2026, 11, 6, 7, 0, 0, TimeSpan.Zero);
        var entries = new List<LogEntry>
        {
            Log(LogKinds.Warning, "Water heater unavailable", at),
            Log(LogKinds.Failed, "Water heater unavailable", at.AddHours(1)),
            Log(LogKinds.Ran, "Switched on", at.AddHours(2)),
            Log(LogKinds.Warning, "Water heater unavailable", at.AddHours(3))
        };

        var review = DayReviewMaker.Make(Friday, Zone, Sources(entries: entries), Now);

        Assert.Equal(new ReviewProblem("Water heater unavailable", 3), Assert.Single(review.Problems));
    }

    [Fact]
    public void Score_IsMadeFromTheDay_AndTheTimeOfTheReviewIsKept()
    {
        var check = Check(deadline: new DateTimeOffset(2026, 11, 6, 5, 30, 0, TimeSpan.Zero), met: true);

        var review = DayReviewMaker.Make(Friday, Zone, Sources(checks: [check]), Now);

        Assert.Equal("1 of 1 goals met · no problems", review.Score);
        Assert.Equal(Now, review.CreatedUtc);
    }

    [Fact]
    public void LimitHits_CountEachLimitThatTurnedADeviceOffThatDay()
    {
        var limit = Limit("limit00000001", "switch.garage_plug", 120);
        var switches = new List<DeviceSwitch>
        {
            Switched("switch.garage_plug", "off", new DateTimeOffset(2026, 11, 6, 9, 0, 0, TimeSpan.Zero), limit.Id),
            Switched("switch.garage_plug", "off", new DateTimeOffset(2026, 11, 6, 13, 0, 0, TimeSpan.Zero), limit.Id),
            Switched("switch.garage_plug", "off", new DateTimeOffset(2026, 11, 7, 9, 0, 0, TimeSpan.Zero), limit.Id)
        };

        var review = DayReviewMaker.Make(Friday, Zone, Sources(instructions: [limit], switches: switches), Now);

        Assert.Equal(2, review.LimitHits[limit.Id]);
        Assert.Single(review.LimitHits);
    }

    [Fact]
    public void LimitHits_IgnoreAnOffThatWasNotALimit()
    {
        var automation = new Instruction { Id = "auto0001", Summary = "Garage at night", Rule = RuleOff("switch.garage_plug") };
        var switches = new List<DeviceSwitch>
        {
            Switched("switch.garage_plug", "off", new DateTimeOffset(2026, 11, 6, 9, 0, 0, TimeSpan.Zero), automation.Id)
        };

        var review = DayReviewMaker.Make(Friday, Zone, Sources(instructions: [automation], switches: switches), Now);

        Assert.Empty(review.LimitHits);
    }

    [Fact]
    public void Score_AddsTheLimitsThatStepped_WhenThereWereAny()
    {
        var limit = Limit("limit00000001", "switch.garage_plug", 120);
        var switches = new List<DeviceSwitch>
        {
            Switched("switch.garage_plug", "off", new DateTimeOffset(2026, 11, 6, 9, 0, 0, TimeSpan.Zero), limit.Id)
        };

        var review = DayReviewMaker.Make(Friday, Zone, Sources(instructions: [limit], switches: switches), Now);

        Assert.Equal("1 limit stepped in · no problems", review.Score);
    }

    [Fact]
    public void LongRuns_AreTheDaysLongestRunsThatStoodOut()
    {
        var earlier = new[] { 30, 30, 30 }.Select((minutes, index) =>
            OnOff("switch.floor_heat", new DateTimeOffset(2026, 11, 2 + index, 6, 0, 0, TimeSpan.Zero), minutes)).SelectMany(pair => pair).ToList();
        var today = OnOff("switch.floor_heat", new DateTimeOffset(2026, 11, 6, 6, 0, 0, TimeSpan.Zero), 150);

        var review = DayReviewMaker.Make(Friday, Zone, Sources(switches: [.. earlier, .. today]), Now);

        var longRun = Assert.Single(review.LongRuns);
        Assert.Equal("switch.floor_heat", longRun.EntityId);
        Assert.Equal(150, longRun.Minutes);
    }

    [Fact]
    public void Adjustments_ListTheDaysLowerings_WithTheDeviceName_AndTheGuardLimit()
    {
        var names = new Dictionary<string, string?> { ["climate.heat_pump"] = "Heat pump" };
        var instructions = new List<Instruction> { Adjustable(guardBelow: 19m) };
        var lowering = Lowering(new DateTimeOffset(2026, 11, 6, 12, 1, 0, TimeSpan.Zero), AdjustmentHow.Restored, lowest: 20.2m);

        var review = DayReviewMaker.Make(Friday, Zone, Sources(instructions: instructions, names: names, adjustments: [lowering]), Now);

        var item = Assert.Single(review.Adjustments);
        Assert.Equal("Heat pump", item.Name);
        Assert.Equal(19m, item.GuardBelow);
        Assert.Equal(AdjustmentHow.Restored, item.How);
        Assert.Equal("1 lowering, coldest 20.2 °C · no problems", review.Score);
    }

    [Fact]
    public void Adjustments_OnlyHoldTheLoweringsThatEndedThatDay()
    {
        var yesterday = Lowering(new DateTimeOffset(2026, 11, 5, 12, 1, 0, TimeSpan.Zero), AdjustmentHow.Restored);

        var review = DayReviewMaker.Make(Friday, Zone, Sources(adjustments: [yesterday]), Now);

        Assert.Empty(review.Adjustments);
        Assert.Equal("no problems", review.Score);
    }

    static Instruction Adjustable(decimal guardBelow)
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

    static AdjustmentCheck Lowering(DateTimeOffset endedUtc, string how, decimal? lowest = null)
    {
        return new AdjustmentCheck
        {
            InstructionId = "abc12345",
            EntityId = "climate.heat_pump",
            StepStartUtc = endedUtc.AddHours(-1),
            PlannedEndUtc = endedUtc,
            EndedUtc = endedUtc,
            AppliedValue = 18m,
            ReturnValue = 20m,
            How = how,
            LowestGuard = lowest is null ? null : new LowestGuardReading("Living room", lowest.Value)
        };
    }

    static ReviewSources Sources(
        List<GoalCheck>? checks = null,
        List<RuleRun>? runs = null,
        List<LogEntry>? entries = null,
        List<Instruction>? instructions = null,
        Dictionary<string, string?>? names = null,
        List<DeviceSwitch>? switches = null,
        List<AdjustmentCheck>? adjustments = null)
    {
        return new ReviewSources(checks ?? [], runs ?? [], entries ?? [], instructions ?? [], switches ?? [], names ?? [], adjustments ?? []);
    }

    static Instruction Limit(string id, string entityId, int minutes)
    {
        return new Instruction
        {
            Id = id,
            Summary = "Garage plug at most 2 h",
            Rule = new Rule
            {
                Trigger = new RuleTrigger { Type = RuleTypes.State, EntityId = entityId, To = "on", ForMinutes = minutes },
                Actions = [new RuleAction { Service = "switch.turn_off", EntityId = entityId }]
            }
        };
    }

    static Rule RuleOff(string entityId)
    {
        return new Rule
        {
            Trigger = new RuleTrigger { Type = RuleTypes.Time, At = "23:00" },
            Actions = [new RuleAction { Service = "switch.turn_off", EntityId = entityId }]
        };
    }

    static DeviceSwitch Switched(string entityId, string state, DateTimeOffset time, string instructionId)
    {
        return new DeviceSwitch
        {
            TimeUtc = time,
            EntityId = entityId,
            State = state,
            Cause = new SwitchCause(SwitchCauseKinds.Automation, "Limit", instructionId),
            MinutesOn = state == "off" ? 120 : null
        };
    }

    // One run of the device: the "on" at start, and the "off" that ended it after the minutes.
    static List<DeviceSwitch> OnOff(string entityId, DateTimeOffset start, int minutes)
    {
        return
        [
            new DeviceSwitch { TimeUtc = start, EntityId = entityId, State = "on", Cause = new SwitchCause(SwitchCauseKinds.Person, null, null) },
            new DeviceSwitch { TimeUtc = start.AddMinutes(minutes), EntityId = entityId, State = "off", MinutesOn = minutes }
        ];
    }

    static GoalCheck Check(DateTimeOffset deadline, bool met = false, decimal ranHours = 2m)
    {
        return new GoalCheck
        {
            InstructionId = "abc12345",
            EntityId = "switch.water_heater",
            DeadlineUtc = deadline,
            Met = met,
            NeededHours = 2m,
            RanHours = ranHours
        };
    }

    static RuleRun Run(DateTimeOffset fired)
    {
        return new RuleRun { InstructionId = "abc12345", FiredUtc = fired };
    }

    static LogEntry Override(string entityId, DateTimeOffset time)
    {
        return new LogEntry { TimeUtc = time, Kind = LogKinds.Override, EntityId = entityId, Message = "Changed by hand" };
    }

    static LogEntry Log(string kind, string message, DateTimeOffset time)
    {
        return new LogEntry { TimeUtc = time, Kind = kind, Message = message };
    }
}
