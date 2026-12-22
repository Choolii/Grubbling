using Grubbling.Planner;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;
using static Grubbling.Tests.Fakes.PlannerRig;

namespace Grubbling.Tests.Planner;

// A goal that must run in one go, such as a dishwasher's program: one unbroken run per deadline, never split, never
// stopped early. Times are UTC. In November Stockholm is one hour ahead, so 19:00 local is 18:00 UTC.
public sealed class OneRunPlanTests
{
    // Tonight 19:00 to 21:00 local is cheap. Tomorrow morning is expensive.
    static readonly decimal[] CheapTonight = Day(0.90m, (19, 0.10m), (20, 0.10m));

    // Tonight 19:00 and 21:00 are cheap, with a dear hour between them. Two cheap hours split around the dear one save
    // far more than a single run does, so a goal that may be split would take them.
    static readonly decimal[] SplitTonight = Day(0.90m, (19, 0.10m), (20, 0.90m), (21, 0.10m), (22, 0.50m));

    [Fact]
    public async Task OneRun_IsPlannedAsOneCheapestRun_EvenWhenASplitWouldSaveALot()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(SplitTonight, Day(0.90m));
        var goal = await rig.SaveGoalAsync(runHours: 2, oneRun: true);

        var plan = await PlanAsync(rig, goal, previous: null);

        // The cheapest single run is 21:00 to 23:00 local, which is 20:00 to 22:00 UTC. It is not split into 19:00 and 21:00.
        Assert.Equal(["switch.turn_on", "switch.turn_off"], plan.Actions.Select(action => action.Service));
        Assert.Equal([Utc(6, 20, 0), Utc(6, 22, 0)], plan.Actions.Select(action => action.AtUtc));
        Assert.StartsWith("Water heater: cheapest 2 h before Sat 06:30 (avg 0.30 SEK/kWh", plan.Lines[0]);
    }

    [Fact]
    public async Task OneRun_WhenTheWindowIsShorterThanTheRun_RunsWholeAndFinishesLate()
    {
        // It is 04:00 local and the deadline is 06:30, so 2 h 29 min is left. A three hour program starts now and
        // runs whole, so it finishes at 07:01, after the deadline.
        await using var rig = new PlannerRig(Utc(7, 3, 0));
        await rig.UsePricesAsync(Day(0.90m), Day(0.90m));
        var goal = await rig.SaveGoalAsync(runHours: 3, oneRun: true);

        var plan = await PlanAsync(rig, goal, previous: null);

        Assert.Equal([Utc(7, 3, 1), Utc(7, 6, 1)], plan.Actions.Select(action => action.AtUtc));
        Assert.Equal("Water heater: not enough time before Sat 06:30, so it runs in one go from 04:01 and finishes at 07:01.", plan.Lines[0]);
    }

    [Fact]
    public async Task OneRun_WithoutPrices_AndNotEnoughTime_RunsWholeAndFinishesLate()
    {
        // No price sensor is set, so the run would go right before the deadline. That is too short for three hours.
        await using var rig = new PlannerRig(Utc(7, 3, 0));
        var goal = await rig.SaveGoalAsync(runHours: 3, oneRun: true);

        var plan = await PlanAsync(rig, goal, previous: null);

        // Sunday's deadline also gets a run right before it, so only Saturday's two actions are checked here.
        Assert.Equal([Utc(7, 3, 1), Utc(7, 6, 1)], plan.Actions.Take(2).Select(action => action.AtUtc));
        Assert.Equal("Water heater: not enough time before Sat 06:30, so it runs in one go from 04:01 and finishes at 07:01.", plan.Lines[0]);
    }

    [Fact]
    public async Task OneRun_ARunThatCrossesADeadline_IsKeptToItsEnd()
    {
        // The run started at 05:00 UTC, before the 05:30 UTC deadline, and it is still going at 05:45 UTC. The deadline has
        // passed, so no window is ahead of the run, but its turn_off must still be planned.
        await using var rig = new PlannerRig(Utc(7, 5, 45));
        await rig.UsePricesAsync(CheapTonight, Day(0.90m));
        rig.SetDeviceState("on", Utc(7, 5, 0));
        var goal = await rig.SaveGoalAsync(runHours: 2, oneRun: true);

        var plan = await PlanAsync(rig, goal, previous: null);

        Assert.Equal(["switch.turn_off"], plan.Actions.Select(action => action.Service));
        Assert.Equal(Utc(7, 7, 0), plan.Actions[0].AtUtc);
        Assert.Equal("Water heater: running in one go, kept until Sat 08:00.", plan.Lines[0]);
    }

    [Fact]
    public async Task OneRun_TwoShortRuns_DoNotCountAsDone_SoAFullRunIsStillPlanned()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(CheapTonight, Day(0.90m));
        rig.SetHistory(History(
            ("off", Utc(6, 5, 30)),
            ("on", Utc(6, 7, 0)),
            ("off", Utc(6, 8, 0)),
            ("on", Utc(6, 9, 0)),
            ("off", Utc(6, 10, 0))));
        var goal = await rig.SaveGoalAsync(runHours: 2, oneRun: true);

        var plan = await PlanAsync(rig, goal, previous: null);

        // Two hours ran in total, but in two pieces of one hour. The program was not run in one go, so the full run is planned.
        Assert.Equal([Utc(6, 18, 0), Utc(6, 20, 0)], plan.Actions.Select(action => action.AtUtc));
        Assert.StartsWith("Water heater: cheapest 2 h before Sat 06:30", plan.Lines[0]);
    }

    [Fact]
    public async Task OneRun_OneUnbrokenRunOfTheNeededLength_CountsAsDone()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(CheapTonight, Day(0.90m));
        rig.SetHistory(History(("off", Utc(6, 5, 30)), ("on", Utc(6, 7, 0)), ("off", Utc(6, 9, 0))));
        var goal = await rig.SaveGoalAsync(runHours: 2, oneRun: true);

        var plan = await PlanAsync(rig, goal, previous: null);

        Assert.Equal("Water heater: already ran long enough for Sat 06:30.", plan.Lines[0]);
        Assert.Empty(plan.Actions);
    }

    [Fact]
    public async Task OneRun_ARunUnderWay_KeepsItsStartAndEnd_WhenNewPricesComeIn()
    {
        await using var rig = new PlannerRig(Utc(6, 17, 0));
        await rig.UsePricesAsync(CheapTonight, Day(0.90m));
        var goal = await rig.SaveGoalAsync(runHours: 2, oneRun: true);
        var first = await PlanAsync(rig, goal, previous: null);

        // The run started at 18:00 UTC. Half an hour later the prices change, and 21:00 to 23:00 local is now the cheapest.
        rig.Time.Now = Utc(6, 18, 30);
        rig.SetDeviceState("on", Utc(6, 18, 0));
        await rig.UsePricesAsync(Day(0.90m, (21, 0.05m), (22, 0.05m)), Day(0.90m));
        var second = await PlanAsync(rig, goal, first);

        // The run is kept: it still ends at 20:00 UTC, and nothing starts it again.
        Assert.Equal(["switch.turn_off"], second.Actions.Select(action => action.Service));
        Assert.Equal(Utc(6, 20, 0), second.Actions[0].AtUtc);
        Assert.Equal("Water heater: running in one go, kept until Fri 21:00.", second.Lines[0]);
    }

    [Fact]
    public async Task OneRun_ARunUnderWay_IsRebuiltFromWhenTheDeviceWentOn_AfterARestart()
    {
        // Nothing is remembered after a restart, so the run is rebuilt from the time the device was switched on.
        await using var rig = new PlannerRig(Utc(6, 18, 30));
        await rig.UsePricesAsync(CheapTonight, Day(0.90m));
        rig.SetDeviceState("on", Utc(6, 18, 1));
        var goal = await rig.SaveGoalAsync(runHours: 2, oneRun: true);

        var plan = await PlanAsync(rig, goal, previous: null);

        Assert.Equal([Utc(6, 20, 1)], plan.Actions.Select(action => action.AtUtc));
        Assert.Equal(["switch.turn_off"], plan.Actions.Select(action => action.Service));
        Assert.Equal("Water heater: running in one go, kept until Fri 21:01.", plan.Lines[0]);
    }

    [Fact]
    public async Task OneRun_ADeviceThatIsOff_IsNotKept()
    {
        await using var rig = new PlannerRig(Utc(6, 17, 0));
        await rig.UsePricesAsync(CheapTonight, Day(0.90m));
        var goal = await rig.SaveGoalAsync(runHours: 2, oneRun: true);
        var first = await PlanAsync(rig, goal, previous: null);

        // The old block covers 18:30, but the device is off, so nothing is kept and the run is planned afresh.
        rig.Time.Now = Utc(6, 18, 30);
        await rig.UsePricesAsync(Day(0.90m, (21, 0.05m), (22, 0.05m)), Day(0.90m));
        var second = await PlanAsync(rig, goal, first);

        Assert.Equal(Utc(6, 20, 0), second.Actions[0].AtUtc);
        Assert.StartsWith("Water heater: cheapest 2 h before Sat 06:30", second.Lines[0]);
    }

    [Fact]
    public async Task OneRun_AManualStart_IsKeptToItsEnd_AndNotRunAgain()
    {
        await using var rig = new PlannerRig(Utc(6, 17, 0));
        await rig.UsePricesAsync(CheapTonight, Day(0.90m));
        var goal = await rig.SaveGoalAsync(runHours: 2, oneRun: true);
        var first = await PlanAsync(rig, goal, previous: null);

        // A person starts the device by hand at 17:30, before the planned run. The program is taken as the run.
        rig.Time.Now = Utc(6, 17, 30);
        rig.SetDeviceState("on", Utc(6, 17, 30));
        var second = await PlanAsync(rig, goal, first);

        // Only the turn_off at the end of the program is planned. No second run is planned for the same deadline.
        Assert.Equal(["switch.turn_off"], second.Actions.Select(action => action.Service));
        Assert.Equal(Utc(6, 19, 30), second.Actions[0].AtUtc);
        Assert.Equal("Water heater: running in one go, kept until Fri 20:30.", second.Lines[0]);
    }

    [Fact]
    public async Task OneRun_ARunUnderWay_IsKeptAcrossAPassOfThePlanner()
    {
        await using var rig = new PlannerRig(Utc(6, 17, 0));
        await rig.UsePricesAsync(CheapTonight, Day(0.90m));
        await rig.SaveGoalAsync(runHours: 2, oneRun: true);
        await rig.Get<PlannerService>().PlanDueAsync();

        // The planner's own memory of the last plan is what keeps the run, so this goes through the service, not the planner.
        rig.Time.Now = Utc(6, 18, 30);
        rig.SetDeviceState("on", Utc(6, 18, 0));
        await rig.UsePricesAsync(Day(0.90m, (21, 0.05m), (22, 0.05m)), Day(0.90m));
        await rig.Get<PlannerService>().PlanDueAsync();

        var planned = await rig.PlannedAsync();
        Assert.Equal([("switch.turn_off", Utc(6, 20, 0))], planned.Select(action => (action.Service, action.AtUtc)));
    }

    static async Task<GoalPlan> PlanAsync(PlannerRig rig, Instruction goal, GoalPlan? previous)
    {
        var prices = await rig.Get<PriceSource>().ReadAsync();
        var plan = await rig.Get<GoalPlanner>().PlanAsync(goal, prices, previous);
        Assert.NotNull(plan);
        return plan;
    }
}
