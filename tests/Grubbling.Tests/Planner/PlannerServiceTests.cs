using Grubbling.Executor;
using Grubbling.Planner;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;
using static Grubbling.Tests.Fakes.PlannerRig;

namespace Grubbling.Tests.Planner;

// The background planner, run one pass at a time through PlanDueAsync. The factory turns the timer off, so each test
// decides when a pass happens and what changed between two passes.
public sealed class PlannerServiceTests
{
    // Tonight 19:00 to 21:00 is cheap. Tomorrow morning is expensive.
    static readonly decimal[] CheapTonight = Day(0.90m, (19, 0.10m), (20, 0.10m));

    [Fact]
    public async Task PlansAnActiveGoal_OnlyOnce_WhenNothingChanges()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(CheapTonight, Day(0.90m));
        await rig.SaveGoalAsync();

        await Pass(rig);
        await Pass(rig);

        Assert.Single(await rig.PlanLogAsync());
        Assert.NotEmpty(await rig.PlannedAsync());
    }

    [Fact]
    public async Task RePlans_WhenTheInstructionChanges()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(CheapTonight, Day(0.90m));
        var goal = await rig.SaveGoalAsync(runHours: 2);
        await Pass(rig);

        var store = rig.Get<InstructionStore>();
        var stored = (await store.GetAsync(goal.Id))!;
        stored.Goal!.RunHours = 3;
        await store.SaveAsync(stored);
        await Pass(rig);

        Assert.Equal(2, (await rig.PlanLogAsync()).Count);
    }

    [Fact]
    public async Task RePlans_WhenTomorrowsPricesArrive()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(CheapTonight, null);
        await rig.SaveGoalAsync();
        await Pass(rig);

        await rig.UsePricesAsync(CheapTonight, Day(0.90m));
        await Pass(rig);

        Assert.Equal(2, (await rig.PlanLogAsync()).Count);
    }

    [Fact]
    public async Task RePlans_WhenTheWaitForPricesIsOver()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(null, null);
        await rig.SaveGoalAsync(readyBy: ["18:00"]);
        await Pass(rig);

        // The planner waited until 14:00 UTC, one hour before a run for the 18:00 deadline would have to start.
        rig.Time.Now = Utc(6, 14, 1);
        await Pass(rig);

        Assert.Equal(2, (await rig.PlanLogAsync()).Count);
    }

    [Fact]
    public async Task RePlans_AtMidnight_WhenTheLocalDateChanges()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(CheapTonight, Day(0.90m));
        await rig.SaveGoalAsync();
        await Pass(rig);

        // 23:30 UTC is 00:30 in Stockholm, on Saturday.
        rig.Time.Now = Utc(6, 23, 30);
        await Pass(rig);

        Assert.Equal(2, (await rig.PlanLogAsync()).Count);
    }

    [Fact]
    public async Task RePlans_WhenAManualOverrideStarts()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(CheapTonight, Day(0.90m));
        var goal = await rig.SaveGoalAsync();
        await Pass(rig);

        var keyBefore = rig.Get<PlannerStatus>().KeyOf(goal.Id);
        await rig.Get<OverrideTracker>().StartOverrideAsync(Heater, rig.Time.Now.AddHours(3));
        await Pass(rig);

        // The goal was planned again, under a new key. The plan is the same, so the log keeps only the first one.
        Assert.NotEqual(keyBefore, rig.Get<PlannerStatus>().KeyOf(goal.Id));
        Assert.Single(await rig.PlanLogAsync());
    }

    [Fact]
    public async Task IgnoresRulesAndGoalsThatAreNotActive()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(CheapTonight, Day(0.90m));
        await rig.Get<InstructionStore>().SaveAsync(
            RuleFixtures.RuleInstruction(RuleFixtures.ActionRule("switch.turn_on", Heater)));
        await rig.SaveGoalAsync(status: InstructionStatus.Paused);
        await rig.SaveGoalAsync(status: InstructionStatus.Ready);

        await Pass(rig);

        Assert.Empty(await rig.PlanLogAsync());
        Assert.Empty(await rig.PlannedAsync());
    }

    [Fact]
    public async Task ForgetsAGoal_ThatIsPausedAfterItWasPlanned()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(CheapTonight, Day(0.90m));
        var goal = await rig.SaveGoalAsync();
        await Pass(rig);
        Assert.NotNull(rig.Get<PlannerStatus>().Get(goal.Id));

        var store = rig.Get<InstructionStore>();
        var paused = (await store.GetAsync(goal.Id))!;
        paused.Status = InstructionStatus.Paused;
        await store.SaveAsync(paused);
        await Pass(rig);

        Assert.Null(rig.Get<PlannerStatus>().Get(goal.Id));
    }

    [Fact]
    public async Task ADeviceThatIsOnWithNoTurnOffQueued_IsPlannedAgain()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(CheapTonight, Day(0.90m));
        var goal = await rig.SaveGoalAsync();
        await Pass(rig);

        // The turn_off was lost, for example after a failed call, and the device is still on.
        await rig.Get<PlanQueue>().RemoveForInstructionAsync(goal.Id);
        rig.SetDeviceState("on");
        await Pass(rig);

        // The plan is the same as before, so the log does not get a copy. The turn_off below shows it was planned again.
        Assert.Single(await rig.PlanLogAsync());
        Assert.Contains((await rig.PlannedAsync()), action =>
            action.Service == "switch.turn_off" && action.AtUtc == NowUtc.AddMinutes(1));
    }

    [Fact]
    public async Task ADueTurnOffThatIsNotRunYet_IsNotPlannedAgain()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(CheapTonight, Day(0.90m));
        await rig.SaveGoalAsync();
        await Pass(rig);

        // The turn_off is due, but the executor has not taken it yet, so it is still queued while the device is on.
        var turnOff = (await rig.PlannedAsync()).Single(action => action.Service == "switch.turn_off");
        rig.Time.Now = turnOff.AtUtc.AddSeconds(30);
        rig.SetDeviceState("on");
        await Pass(rig);

        Assert.Single(await rig.PlanLogAsync());
    }

    [Fact]
    public async Task ADeviceTheUserHasTakenOver_IsNotPlannedAgainForAMissingTurnOff()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(CheapTonight, Day(0.90m));
        var goal = await rig.SaveGoalAsync();
        await Pass(rig);

        // The override changes the key, so the goal is planned once more. After that the user's device is left alone.
        await rig.Get<OverrideTracker>().StartOverrideAsync(Heater, rig.Time.Now.AddHours(3));
        await Pass(rig);
        await rig.Get<PlanQueue>().RemoveForInstructionAsync(goal.Id);
        rig.SetDeviceState("on");
        await Pass(rig);

        Assert.Single(await rig.PlanLogAsync());
    }

    [Fact]
    public async Task PricesThatVanishForAMoment_KeepAPlanMadeWithPrices()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(CheapTonight, Day(0.90m));
        var goal = await rig.SaveGoalAsync();
        await Pass(rig);

        await rig.UsePricesAsync(null, null);
        await Pass(rig);
        Assert.Single(await rig.PlanLogAsync());

        // The prices come back with a change, so the goal is planned again with them. The plan itself is the same.
        var keyBefore = rig.Get<PlannerStatus>().KeyOf(goal.Id);
        await rig.UsePricesAsync(Day(0.90m, (3, 0.50m), (19, 0.10m), (20, 0.10m)), Day(0.90m));
        await Pass(rig);
        Assert.NotEqual(keyBefore, rig.Get<PlannerStatus>().KeyOf(goal.Id));
        Assert.Single(await rig.PlanLogAsync());
    }

    [Fact]
    public async Task ACheaperPriceAtTheSameCountAndEnd_StillRePlans()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(CheapTonight, Day(0.90m));
        var goal = await rig.SaveGoalAsync();
        await Pass(rig);

        // Same number of prices, and the same last hour, but one price is different. The chosen hours do not change, so the
        // plan is the same. The goal is still planned again, which shows in its plan key.
        var keyBefore = rig.Get<PlannerStatus>().KeyOf(goal.Id);
        await rig.UsePricesAsync(Day(0.90m, (3, 0.50m), (19, 0.10m), (20, 0.10m)), Day(0.90m));
        await Pass(rig);

        Assert.NotEqual(keyBefore, rig.Get<PlannerStatus>().KeyOf(goal.Id));
        Assert.Single(await rig.PlanLogAsync());
    }

    [Fact]
    public async Task ADueTurnOffThatWasTakenAndDeviceStillOn_IsNotAskedAgainWithinRetryAfter()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(CheapTonight, Day(0.90m));
        await rig.SaveGoalAsync();
        await Pass(rig);

        // The device was turned on at 18:00 and the turn_off is due at 20:00. The executor takes it and runs it, but
        // in dry run nothing changes, so the device stays on.
        var turnOff = (await rig.PlannedAsync()).Single(action => action.Service == "switch.turn_off");
        rig.SetDeviceState("on", changedUtc: turnOff.AtUtc.AddHours(-2));
        rig.Time.Now = turnOff.AtUtc.AddSeconds(30);
        await rig.Get<PlanQueue>().TakeDueAsync(rig.Time.Now);

        for (var minute = 0; minute < 3; minute++)
        {
            rig.Time.Now = rig.Time.Now.AddMinutes(1);
            await Pass(rig);
        }

        Assert.Single(await rig.PlanLogAsync());
    }

    [Fact]
    public async Task ADeviceTurnedOnAgainAfterItsTurnOffWasDue_IsPlannedAgain()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(CheapTonight, Day(0.90m));
        await rig.SaveGoalAsync();
        await Pass(rig);

        var turnOff = (await rig.PlannedAsync()).Single(action => action.Service == "switch.turn_off");
        rig.Time.Now = turnOff.AtUtc.AddSeconds(30);
        await rig.Get<PlanQueue>().TakeDueAsync(rig.Time.Now);
        rig.SetDeviceState("on", changedUtc: turnOff.AtUtc.AddHours(-2));
        await Pass(rig);

        // Something else switches the device off, and later on again. That change came after the turn_off was due.
        rig.SetDeviceState("off", changedUtc: turnOff.AtUtc.AddMinutes(5));
        rig.Time.Now = turnOff.AtUtc.AddMinutes(6);
        await Pass(rig);

        rig.SetDeviceState("on", changedUtc: turnOff.AtUtc.AddMinutes(10));
        rig.Time.Now = turnOff.AtUtc.AddMinutes(11);
        await Pass(rig);

        Assert.Equal(2, (await rig.PlanLogAsync()).Count);
        Assert.Contains(await rig.PlannedAsync(), action =>
            action.Service == "switch.turn_off" && action.AtUtc > rig.Time.Now);
    }

    [Fact]
    public async Task ADueTurnOffThatWasMissed_IsAskedForAgainAfterFifteenMinutes()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(CheapTonight, Day(0.90m));
        await rig.SaveGoalAsync();
        await Pass(rig);

        // The device was turned on at 18:00 and the turn_off is due at 20:00. The executor takes it, but the device
        // ignores it and stays on.
        var turnOff = (await rig.PlannedAsync()).Single(action => action.Service == "switch.turn_off");
        rig.SetDeviceState("on", changedUtc: turnOff.AtUtc.AddHours(-2));
        rig.Time.Now = turnOff.AtUtc.AddSeconds(30);
        await rig.Get<PlanQueue>().TakeDueAsync(rig.Time.Now);

        // Sixteen minutes after it was due, the device is still on. Grubbling asks again, so a missed turn_off is retried.
        rig.Time.Now = turnOff.AtUtc.AddMinutes(16);
        await Pass(rig);

        Assert.Equal(2, (await rig.PlanLogAsync()).Count);
        Assert.Contains(await rig.PlannedAsync(), action =>
            action.Service == "switch.turn_off" && action.AtUtc > rig.Time.Now);
    }

    [Fact]
    public async Task ADeviceOnOutsideAnyRun_IsAskedForOnceAndNotAgainWithinRetryAfter()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(CheapTonight, Day(0.90m));

        // No run is needed, so the plan has no run blocks. The only action is the safety turn_off for the device that is on.
        await rig.SaveGoalAsync(runHours: 0);
        rig.SetDeviceState("on", changedUtc: NowUtc.AddHours(-3));
        await Pass(rig);

        var turnOff = (await rig.PlannedAsync()).Single();
        Assert.Equal("switch.turn_off", turnOff.Service);
        Assert.Equal(NowUtc.AddMinutes(1), turnOff.AtUtc);

        // The executor takes the turn_off and runs it. In dry run the device stays on.
        rig.Time.Now = turnOff.AtUtc.AddSeconds(30);
        await rig.Get<PlanQueue>().TakeDueAsync(rig.Time.Now);

        foreach (var minute in new[] { 2, 5, 10, 14 })
        {
            rig.Time.Now = NowUtc.AddMinutes(minute);
            await Pass(rig);
        }

        Assert.Single(await rig.PlanLogAsync());
    }

    [Fact]
    public async Task ADueTurnOffStillQueued_CountsEvenWhenTheDeviceChangedAfterIt()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(CheapTonight, Day(0.90m));
        await rig.SaveGoalAsync();
        await Pass(rig);

        // The turn_off is due and the executor has not run it yet, so it is still queued. The device changed after
        // it was due, but the queued turn_off already covers the device, so the goal is not planned again.
        var turnOff = (await rig.PlannedAsync()).Single(action => action.Service == "switch.turn_off");
        rig.Time.Now = turnOff.AtUtc.AddSeconds(30);
        rig.SetDeviceState("on", changedUtc: turnOff.AtUtc.AddSeconds(10));
        await Pass(rig);

        Assert.Single(await rig.PlanLogAsync());
    }

    [Fact]
    public async Task ACorruptPriceHistory_DoesNotStopTheGoalsFromBeingPlanned()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(CheapTonight, Day(0.90m));
        await rig.SaveGoalAsync();

        // The price history is only read by the goal checks, so a broken file must not stop the plan.
        Directory.CreateDirectory(rig.App.DataDirectory);
        await File.WriteAllTextAsync(Path.Combine(rig.App.DataDirectory, "price-history-v2.json"), "{not json");

        await Pass(rig);

        Assert.Single(await rig.PlanLogAsync());
        Assert.NotEmpty(await rig.PlannedAsync());
    }

    static Task Pass(PlannerRig rig)
    {
        return rig.Get<PlannerService>().PlanDueAsync();
    }
}
