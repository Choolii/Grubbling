using Grubbling.Executor;
using Grubbling.Planner;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;
using static Grubbling.Tests.Fakes.PlannerRig;

namespace Grubbling.Tests.Planner;

// When a goal stops while its device is still running, the action log says so. Grubbling never calls the device here.
public sealed class StoppedGoalsTests
{
    const string StillOn = "Water heater is still on. Grubbling has stopped planning it, so turn it off yourself if you want it off.";

    [Fact]
    public async Task PausingAGoal_WhileItsDeviceIsOn_WarnsInTheLog()
    {
        await using var rig = new PlannerRig();
        var goal = await rig.SaveGoalAsync();
        rig.SetDeviceState("on");

        await rig.Get<InstructionService>().PauseAsync(goal.Id);

        var warning = Assert.Single(await Warnings(rig));
        Assert.Equal(StillOn, warning.Message);
        Assert.Equal(goal.Id, warning.InstructionId);
        Assert.Equal(Heater, warning.EntityId);
    }

    [Fact]
    public async Task PausingAGoal_WhileItsDeviceIsOff_LogsNoWarning()
    {
        await using var rig = new PlannerRig();
        var goal = await rig.SaveGoalAsync();

        await rig.Get<InstructionService>().PauseAsync(goal.Id);

        Assert.Empty(await Warnings(rig));
    }

    [Fact]
    public async Task DeletingAPausedGoal_WhileItsDeviceIsOn_WarnsInTheLog()
    {
        await using var rig = new PlannerRig();
        var goal = await rig.SaveGoalAsync(status: InstructionStatus.Paused);
        rig.SetDeviceState("on");

        await rig.Get<InstructionService>().DeleteAsync(goal.Id);

        var warning = Assert.Single(await Warnings(rig));
        Assert.Equal(StillOn, warning.Message);
    }

    static async Task<List<LogEntry>> Warnings(PlannerRig rig)
    {
        var entries = await rig.Get<ActionLog>().ListAsync(ActionLog.MaxEntries);
        return entries.Where(entry => entry.Kind == LogKinds.Warning).ToList();
    }
}
