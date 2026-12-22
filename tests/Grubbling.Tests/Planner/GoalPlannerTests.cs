using System.Net;
using Grubbling.Executor;
using Grubbling.Planner;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;
using static Grubbling.Tests.Fakes.PlannerRig;

namespace Grubbling.Tests.Planner;

// The whole planning path, through the real app with a fake Home Assistant: the goal, the history, the price sensor,
// the windows, and the actions that end up in the plan queue. Times are UTC unless a comment says local.
public sealed class GoalPlannerTests
{
    // Tonight 19:00 to 21:00 is cheap. Tomorrow morning is expensive.
    static readonly decimal[] CheapTonight = Day(0.90m, (19, 0.10m), (20, 0.10m));

    [Fact]
    public async Task TonightIsCheaperThanTomorrowMorning_SoTheRunForTomorrowIsPlannedTonight()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(CheapTonight, Day(0.90m));
        var goal = await rig.SaveGoalAsync(runHours: 2);

        var plan = await PlanAsync(rig, goal);

        Assert.Equal(["switch.turn_on", "switch.turn_off"], plan.Actions.Select(action => action.Service));
        Assert.Equal([Utc(6, 18, 0), Utc(6, 20, 0)], plan.Actions.Select(action => action.AtUtc));
        Assert.StartsWith("Water heater: cheapest 2 h before Sat 06:30 (avg 0.10 SEK/kWh, the window averages ", plan.Lines[0]);
    }

    [Fact]
    public async Task HistoryCountsTowardTheRun_SoOnlyTheRestIsPlanned()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(Day(0.90m, (15, 0.10m)), Day(0.90m));
        rig.SetHistory(History(
            ("off", Utc(6, 5, 30)),
            ("on", Utc(6, 9, 0)),
            ("off", Utc(6, 10, 0))));
        var goal = await rig.SaveGoalAsync(runHours: 2);

        var plan = await PlanAsync(rig, goal);

        // The device ran one hour since the window opened at 05:30, so one more hour is planned: the cheapest, at 15:00 local.
        Assert.Equal([Utc(6, 14, 0), Utc(6, 15, 0)], plan.Actions.Select(action => action.AtUtc));
        Assert.StartsWith("Water heater: cheapest 1 h before Sat 06:30", plan.Lines[0]);
    }

    [Fact]
    public async Task AGoalThatAlreadyRanLongEnough_PlansNothingForThatDeadline()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(CheapTonight, Day(0.90m));
        rig.SetHistory(History(("off", Utc(6, 5, 30)), ("on", Utc(6, 7, 0))));
        var goal = await rig.SaveGoalAsync(runHours: 2);

        var plan = await PlanAsync(rig, goal);

        // Three hours of running since 05:30 is more than the two the goal asks for.
        Assert.Equal("Water heater: already ran long enough for Sat 06:30.", plan.Lines[0]);
        Assert.Empty(plan.Actions);
    }

    [Fact]
    public async Task WaitingForTomorrowsPrices_PlansNothingYet_AndSetsARetryTime()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(Day(0.90m), null);
        var goal = await rig.SaveGoalAsync(runHours: 2);

        var plan = await PlanAsync(rig, goal);

        // The deadline is 19 hours away, so the planner waits. It looks again at 02:30 UTC, when the wait is over.
        Assert.Empty(plan.Actions);
        Assert.Equal("Water heater: waiting for prices for Sat 06:30.", plan.Lines[0]);
        Assert.Equal(Utc(7, 2, 30), plan.RetryAtUtc);
    }

    [Fact]
    public async Task WhenThePricesAreStillMissingAndTheDeadlineIsClose_TheRunEndsAtTheDeadline()
    {
        await using var rig = new PlannerRig(Utc(7, 3, 0));
        await rig.UsePricesAsync(Day(0.90m), null);
        var goal = await rig.SaveGoalAsync(runHours: 2);

        var plan = await PlanAsync(rig, goal);

        // Two hours are needed and the deadline is 2.5 hours away, so there is no time left to wait for prices.
        Assert.Equal([Utc(7, 3, 30), Utc(7, 5, 30)], plan.Actions.Select(action => action.AtUtc));
        Assert.Equal("Water heater: no prices yet, so it runs right before Sat 06:30.", plan.Lines[0]);
    }

    [Fact]
    public async Task WithoutAPriceSensor_TheRunEndsAtTheDeadline()
    {
        await using var rig = new PlannerRig();
        var goal = await rig.SaveGoalAsync(runHours: 2);

        var plan = await PlanAsync(rig, goal);

        // Saturday's deadline is the first window. Sunday's deadline also gets a run right before it.
        Assert.Equal([Utc(7, 3, 30), Utc(7, 5, 30)], plan.Actions.Take(2).Select(action => action.AtUtc));
        Assert.Equal("Water heater: no price sensor is set, so it runs right before Sat 06:30.", plan.Lines[0]);
    }

    [Fact]
    public async Task WhenTheDeviceIsOnAndNoBlockCoversNow_ItIsTurnedOffOneMinuteFromNow()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(CheapTonight, Day(0.90m));
        rig.SetDeviceState("on");
        var goal = await rig.SaveGoalAsync(runHours: 2);

        var plan = await PlanAsync(rig, goal);

        var first = plan.Actions[0];
        Assert.Equal("switch.turn_off", first.Service);
        Assert.Equal(NowUtc.AddMinutes(1), first.AtUtc);
        Assert.Equal("Not a planned running time, so Grubbling turns it off.", first.Reason);
    }

    [Fact]
    public async Task AFailedHistoryRead_PlansAsIfTheDeviceHasNotRunYet()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(CheapTonight, Day(0.90m));
        rig.SetHistoryFailure();
        var goal = await rig.SaveGoalAsync(runHours: 2);

        var plan = await PlanAsync(rig, goal);

        Assert.Equal(Utc(6, 18, 0), plan.Actions[0].AtUtc);
        Assert.StartsWith("Water heater: cheapest 2 h before Sat 06:30", plan.Lines[0]);
    }

    [Fact]
    public async Task WhileTheHomeZoneIsUnknown_NothingIsPlanned()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(CheapTonight, Day(0.90m));
        rig.Routes["/api/config"].Replace((HttpStatusCode.InternalServerError, "{}"));
        var goal = await rig.SaveGoalAsync(runHours: 2);

        var plan = await TryPlanAsync(rig, goal);

        Assert.Null(plan);
        Assert.Empty(await rig.PlannedAsync());
    }

    [Fact]
    public async Task PlansWithThePricesItIsGiven_NotWithThePricesInHomeAssistant()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(CheapTonight, Day(0.90m));
        var goal = await rig.SaveGoalAsync(runHours: 2);

        // The pass reads the prices once and hands them over, so the planner must not read the sensor again.
        var plan = await rig.Get<GoalPlanner>().PlanAsync(goal, new PriceList([], "SEK/kWh"));

        Assert.NotNull(plan);
        Assert.Equal("Water heater: waiting for prices for Sat 06:30.", plan.Lines[0]);
        Assert.DoesNotContain(plan.Actions, action => action.Service == "switch.turn_on");
    }

    [Fact]
    public async Task AGoalPausedWhileItIsPlanned_LeavesNoActionsBehind()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(CheapTonight, Day(0.90m));
        var goal = await rig.SaveGoalAsync(runHours: 2);

        // The pause lands while the planner is reading the device, in the middle of the pass.
        rig.Routes[HeaterRoute].BeforeAnswer = () => rig.Get<InstructionService>().PauseAsync(goal.Id);

        var plan = await TryPlanAsync(rig, goal);

        Assert.Null(plan);
        Assert.Empty(await rig.PlannedAsync());
    }

    [Fact]
    public async Task AGoalEditedWhileItIsPlanned_LeavesNoActionsOfTheOldVersion()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(CheapTonight, Day(0.90m));
        var goal = await rig.SaveGoalAsync(runHours: 2);

        rig.Routes[HeaterRoute].BeforeAnswer = async () =>
        {
            var store = rig.Get<InstructionStore>();
            var edited = (await store.GetAsync(goal.Id))!;
            edited.Goal!.RunHours = 3;
            await store.SaveAsync(edited);
        };

        var plan = await TryPlanAsync(rig, goal);

        Assert.Null(plan);
        Assert.Empty(await rig.PlannedAsync());
    }

    [Fact]
    public async Task AGoalWhoseDeviceIsGone_PlansNothing_AndRemovesItsOldActions()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(CheapTonight, Day(0.90m));
        rig.Routes["/api/states/switch.gone"] = new FakeRoute(HttpStatusCode.NotFound, "{\"message\":\"Entity not found.\"}");
        var goal = await rig.SaveGoalAsync(entityId: "switch.gone");
        await rig.Get<PlanQueue>().ReplaceForInstructionAsync(goal.Id, [
            new PlannedAction
            {
                InstructionId = goal.Id,
                AtUtc = NowUtc.AddHours(8),
                Service = "switch.turn_on",
                EntityId = "switch.gone",
                Reason = "An action from before the device went"
            }
        ]);

        var plan = await PlanAsync(rig, goal);

        Assert.Equal("switch.gone is not in Home Assistant, so nothing is planned.", plan.Lines[0]);
        Assert.Empty(plan.Actions);
        Assert.Empty(await rig.PlannedAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhenHomeAssistantHasNoHistory_TheRunsAreCountedFromTheActionLog(bool historyFails)
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(Day(0.90m, (15, 0.10m)), Day(0.90m));
        if (historyFails)
        {
            rig.SetHistoryFailure();
        }

        var goal = await rig.SaveGoalAsync(runHours: 2);
        var log = rig.Get<ActionLog>();
        await log.AddAsync(RanEntry(goal.Id, "switch.turn_on", Utc(6, 7, 0)));
        await log.AddAsync(RanEntry(goal.Id, "switch.turn_off", Utc(6, 8, 0)));

        var plan = await PlanAsync(rig, goal);

        // One hour ran according to the log, so one more hour is planned: the cheapest, at 15:00 local.
        Assert.Equal([Utc(6, 14, 0), Utc(6, 15, 0)], plan.Actions.Select(action => action.AtUtc));
        Assert.StartsWith("Water heater: cheapest 1 h before Sat 06:30", plan.Lines[0]);
    }

    static LogEntry RanEntry(string instructionId, string service, DateTimeOffset atUtc)
    {
        return new LogEntry
        {
            TimeUtc = atUtc,
            Kind = LogKinds.Ran,
            InstructionId = instructionId,
            EntityId = Heater,
            Service = service,
            Message = "Floor heat before the shower"
        };
    }

    static async Task<GoalPlan> PlanAsync(PlannerRig rig, Instruction goal)
    {
        var plan = await TryPlanAsync(rig, goal);
        Assert.NotNull(plan);
        return plan;
    }

    // Plans with the prices the home has now, as the planner pass does.
    static async Task<GoalPlan?> TryPlanAsync(PlannerRig rig, Instruction goal)
    {
        var prices = await rig.Get<PriceSource>().ReadAsync();
        return await rig.Get<GoalPlanner>().PlanAsync(goal, prices);
    }
}
