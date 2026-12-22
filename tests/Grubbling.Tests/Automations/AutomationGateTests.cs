using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Automations;

// The sync pass and the actions that change a rule share one gate. These tests make the two race for the same rule.
public sealed class AutomationGateTests
{
    [Fact]
    public async Task ASyncPass_DoesNotRevertAPause_MadeWhileItRan()
    {
        // The sync reads the automation, and a pause starts at that moment. The pause must wait for the pass to end, and the
        // pass must not save the copy it read before the pause, which would turn the rule back into an active one.
        using var folder = new TempDirectory();
        var rig = new AutomationRig(folder);
        var instruction = await SaveWrittenRuleAsync(rig);
        rig.Settings.DryRun = true;
        Task? pause = null;
        rig.Handler.BeforeResponse = () =>
        {
            pause = PauseAsync(rig, instruction.Id);
            return Task.CompletedTask;
        };

        await rig.Sync.CheckAllAsync();
        await pause!;

        var saved = await rig.Store.GetAsync(instruction.Id);
        Assert.Equal(InstructionStatus.Paused, saved!.Status);
        Assert.False(rig.Automations.Saved.ContainsKey(instruction.AutomationId));
    }

    [Fact]
    public async Task ASyncPass_DoesNotDeleteAnAutomation_WhileItsRuleIsBeingActivated()
    {
        // Activation writes the automation and then saves the rule as active. A pass that runs in between must not take the
        // automation for an orphan, because its rule is about to be active.
        using var folder = new TempDirectory();
        var rig = new AutomationRig(folder);
        var instruction = await rig.SaveActiveRuleAsync(status: InstructionStatus.Ready);
        Task? sync = null;

        await rig.Gate.RunAsync(async () =>
        {
            Assert.Null(await rig.Sync.TryWriteAsync(instruction));
            sync = Task.Run(() => rig.Sync.CheckAllAsync());
            instruction.Status = InstructionStatus.Active;
            await rig.Store.SaveAsync(instruction);
        });
        await sync!;

        Assert.True(rig.Automations.Saved.ContainsKey(instruction.AutomationId));
        var saved = await rig.Store.GetAsync(instruction.Id);
        Assert.Equal(InstructionStatus.Active, saved!.Status);
    }

    // What a pause does, under the gate: the automation is deleted, and the rule is saved as paused. The pause runs on
    // another task, the way a request does, so the sync pass that is reading the automation can finish first.
    static Task PauseAsync(AutomationRig rig, string instructionId)
    {
        return Task.Run(() => rig.Gate.RunAsync(async () =>
        {
            var instruction = (await rig.Store.GetAsync(instructionId))!;
            await rig.Sync.DeleteAsync(instructionId);
            instruction.Status = InstructionStatus.Paused;
            await rig.Store.SaveAsync(instruction);
        }));
    }

    // An active rule whose automation is written and saved, the way activation leaves it.
    static async Task<Instruction> SaveWrittenRuleAsync(AutomationRig rig)
    {
        var instruction = await rig.SaveActiveRuleAsync();
        Assert.Null(await rig.Sync.TryWriteAsync(instruction));
        await rig.Store.SaveAsync(instruction);
        return instruction;
    }
}
