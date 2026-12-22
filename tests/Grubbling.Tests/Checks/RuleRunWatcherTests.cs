using Grubbling.Automations;
using Grubbling.Checks;
using Grubbling.Executor;
using Grubbling.HomeAssistant;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Checks;

public sealed class RuleRunWatcherTests
{
    static readonly DateTimeOffset Start = AutomationRig.StartUtc;

    [Fact]
    public async Task OnFired_RecordsTheRun_WithWhatEachCallShouldDo()
    {
        using var folder = new TempDirectory();
        var rig = new AutomationRig(folder);
        var instruction = await rig.SaveActiveRuleAsync();

        await rig.Watcher.OnFiredAsync(Fired(instruction.Id, "ctx1"), default);

        var run = Assert.Single(await rig.Runs.ListAsync(instruction.Id, 10));
        Assert.Equal("ctx1", run.ContextId);
        Assert.Equal(Start, run.FiredUtc);
        Assert.False(run.DryRun);
        var action = Assert.Single(run.Actions);
        Assert.Equal("switch.turn_on", action.Service);
        Assert.Equal("switch.floor_heat", action.EntityId);
        Assert.Equal("on", action.Expected);
    }

    [Fact]
    public async Task OnFired_WritesOneRanLine_ToTheActionLog()
    {
        using var folder = new TempDirectory();
        var rig = new AutomationRig(folder);
        var instruction = await rig.SaveActiveRuleAsync();

        await rig.Watcher.OnFiredAsync(Fired(instruction.Id, "ctx1"), default);

        var entry = Assert.Single(await rig.Log.ListAsync(10));
        Assert.Equal(LogKinds.Ran, entry.Kind);
        Assert.Equal(instruction.Id, entry.InstructionId);
        Assert.Equal("Rule: Floor heat on at 06:30", entry.Message);
    }

    [Fact]
    public async Task OnFired_IgnoresTheAutomationOfAnInstructionThatIsNotActive()
    {
        using var folder = new TempDirectory();
        var rig = new AutomationRig(folder);
        var instruction = await rig.SaveActiveRuleAsync(status: InstructionStatus.Paused);

        await rig.Watcher.OnFiredAsync(Fired(instruction.Id, "ctx1"), default);

        Assert.Empty(await rig.Runs.ListAsync(null, 10));
        Assert.Empty(await rig.Log.ListAsync(10));
    }

    [Fact]
    public async Task OnFired_IgnoresAnAutomationThatIsNotGrubblings()
    {
        using var folder = new TempDirectory();
        var rig = new AutomationRig(folder);
        await rig.SaveActiveRuleAsync();

        await rig.Watcher.OnFiredAsync(new AutomationFired("kitchen_lights", "automation.kitchen", "ctx1"), default);

        Assert.Empty(await rig.Runs.ListAsync(null, 10));
    }

    [Fact]
    public async Task FollowThrough_IsCheckedOnlyAfterThirtySeconds()
    {
        using var folder = new TempDirectory();
        var rig = new AutomationRig(folder);
        var instruction = await rig.SaveActiveRuleAsync();
        rig.Cache.Load([EntityStates.Create("switch.floor_heat", "on")]);
        await rig.Watcher.OnFiredAsync(Fired(instruction.Id, "ctx1"), default);

        await rig.Watcher.CheckFollowThroughAsync(Start.AddSeconds(29), default);
        var early = Assert.Single(await rig.Runs.ListAsync(instruction.Id, 10));
        Assert.Null(early.Actions[0].Followed);

        await rig.Watcher.CheckFollowThroughAsync(Start.AddSeconds(30), default);
        var later = Assert.Single(await rig.Runs.ListAsync(instruction.Id, 10));
        Assert.Equal(true, later.Actions[0].Followed);
        Assert.Equal("on", later.Actions[0].Actual);
    }

    [Fact]
    public async Task FollowThrough_IsFalse_WhenTheDeviceStayedOff()
    {
        using var folder = new TempDirectory();
        var rig = new AutomationRig(folder);
        var instruction = await rig.SaveActiveRuleAsync();
        rig.Cache.Load([EntityStates.Create("switch.floor_heat", "off")]);
        await rig.Watcher.OnFiredAsync(Fired(instruction.Id, "ctx1"), default);

        await rig.Watcher.CheckFollowThroughAsync(Start.AddSeconds(30), default);

        var run = Assert.Single(await rig.Runs.ListAsync(instruction.Id, 10));
        Assert.Equal(false, run.Actions[0].Followed);
        Assert.Equal("off", run.Actions[0].Actual);
    }

    [Fact]
    public async Task FollowThrough_IsNotJudged_InDryRun()
    {
        using var folder = new TempDirectory();
        var rig = new AutomationRig(folder, dryRun: true);
        var instruction = await rig.SaveActiveRuleAsync();
        rig.Cache.Load([EntityStates.Create("switch.floor_heat", "off")]);
        await rig.Watcher.OnFiredAsync(Fired(instruction.Id, "ctx1"), default);

        await rig.Watcher.CheckFollowThroughAsync(Start.AddMinutes(5), default);

        var run = Assert.Single(await rig.Runs.ListAsync(instruction.Id, 10));
        Assert.True(run.DryRun);
        Assert.Null(run.Actions[0].Followed);
        Assert.Null(run.Actions[0].Actual);
        Assert.Equal(LogKinds.DryRun, Assert.Single(await rig.Log.ListAsync(10)).Kind);
    }

    [Fact]
    public async Task Loop_PausesTheRule_AndTurnsItsAutomationOff_WithoutDeletingIt()
    {
        // A looping rule must stop, but its automation stays in Home Assistant, turned off, so the user can see it.
        using var folder = new TempDirectory();
        var rig = new AutomationRig(folder);
        var instruction = await rig.SaveActiveRuleAsync();
        Assert.Null(await rig.Sync.TryWriteAsync(instruction));
        await rig.Store.SaveAsync(instruction);

        for (var index = 0; index <= LoopGuard.MaxFires; index++)
        {
            await rig.Watcher.OnFiredAsync(Fired(instruction.Id, $"ctx{index}"), default);
        }

        var saved = await rig.Store.GetAsync(instruction.Id);
        Assert.Equal(InstructionStatus.Paused, saved!.Status);
        Assert.True(rig.Automations.Saved.ContainsKey(instruction.AutomationId));
        Assert.Contains("POST /api/services/automation/turn_off", rig.Handler.Calls);
        Assert.DoesNotContain(rig.Handler.Calls, call => call.StartsWith("DELETE", StringComparison.Ordinal));
        Assert.Contains((await rig.Log.ListAsync(100)), entry => entry.Kind == LogKinds.Paused);
    }

    [Fact]
    public async Task Loop_LeavesAHandEditedAutomationsFlag_AsItWas()
    {
        using var folder = new TempDirectory();
        var rig = new AutomationRig(folder);
        var instruction = await rig.SaveActiveRuleAsync();
        instruction.AutomationFlag = AutomationFlags.Changed;
        await rig.Store.SaveAsync(instruction);

        for (var index = 0; index <= LoopGuard.MaxFires; index++)
        {
            await rig.Watcher.OnFiredAsync(Fired(instruction.Id, $"ctx{index}"), default);
        }

        var saved = await rig.Store.GetAsync(instruction.Id);
        Assert.Equal(AutomationFlags.Changed, saved!.AutomationFlag);
    }

    static AutomationFired Fired(string instructionId, string contextId)
    {
        return new AutomationFired(AutomationBuilder.IdFor(instructionId), "automation.grubbling_floor_heat", contextId);
    }
}
