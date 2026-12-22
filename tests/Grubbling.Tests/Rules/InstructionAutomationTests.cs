using System.Net;
using Grubbling.Automations;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Rules;

// The automation side of the instruction workflow: activating, pausing and deleting write or remove the automation of a rule,
// and a rule whose automation cannot be written is not active.
public sealed class InstructionAutomationTests
{
    [Fact]
    public async Task Activate_WritesTheAutomation_AndMakesTheRuleActive()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, "unused");
        var id = await SaveReadyRuleAsync(rig);

        var instruction = await rig.Service.ActivateAsync(id);

        Assert.Equal(InstructionStatus.Active, instruction.Status);
        Assert.Null(instruction.AutomationError);
        Assert.NotNull(instruction.AutomationFingerprint);
        Assert.Contains($"POST /api/config/automation/config/grubbling_{id}", rig.HomeHandler.Calls);
    }

    [Fact]
    public async Task Activate_LeavesTheRuleNotActive_AndShowsTheReason_WhenHomeAssistantRefuses()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, "unused");
        var id = await SaveReadyRuleAsync(rig);
        rig.AutomationRoute.Replace((HttpStatusCode.BadRequest, "{\"message\":\"Message malformed: invalid trigger\"}"));

        var instruction = await rig.Service.ActivateAsync(id);

        Assert.Equal(InstructionStatus.Ready, instruction.Status);
        Assert.NotNull(instruction.AutomationError);
        Assert.StartsWith("Could not write the automation: ", instruction.AutomationError);
        Assert.Null(instruction.ActivatedUtc);
        Assert.Equal(InstructionStatus.Ready, (await rig.Store.GetAsync(id))!.Status);
    }

    [Fact]
    public async Task Activate_WritesNoAutomation_ForAGoal()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, "unused");
        var goal = new Instruction
        {
            Text = "Water heater ready by 06:30",
            Status = InstructionStatus.Ready,
            Goal = RuleFixtures.GoalFor("switch.water_heater")
        };
        await rig.Store.SaveAsync(goal);

        var instruction = await rig.Service.ActivateAsync(goal.Id);

        Assert.Equal(InstructionStatus.Active, instruction.Status);
        Assert.DoesNotContain(rig.HomeHandler.Calls, call => call.StartsWith("POST /api/config/automation", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Pause_DeletesTheAutomation_AndLeavesNothingBehind()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, "unused");
        var id = await SaveReadyRuleAsync(rig);
        await rig.Service.ActivateAsync(id);

        var instruction = await rig.Service.PauseAsync(id);

        Assert.Equal(InstructionStatus.Paused, instruction.Status);
        Assert.Null(instruction.AutomationFingerprint);
        Assert.Contains($"DELETE /api/config/automation/config/grubbling_{id}", rig.HomeHandler.Calls);
    }

    [Fact]
    public async Task Pause_KeepsTheRuleActive_WhenTheAutomationCannotBeRemoved()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, "unused");
        var id = await SaveReadyRuleAsync(rig);
        await rig.Service.ActivateAsync(id);
        rig.AutomationRoute.Replace((HttpStatusCode.InternalServerError, "boom"));

        await Assert.ThrowsAsync<HttpRequestException>(() => rig.Service.PauseAsync(id));

        Assert.Equal(InstructionStatus.Active, (await rig.Store.GetAsync(id))!.Status);
    }

    [Fact]
    public async Task Delete_OfAPausedRule_SendsTheDelete_SoNoAutomationIsLeftBehind()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, "unused");
        var id = await SaveReadyRuleAsync(rig);
        await rig.Service.ActivateAsync(id);
        await rig.Service.PauseAsync(id);
        var callsBefore = rig.HomeHandler.Calls.Count;

        var deleted = await rig.Service.DeleteAsync(id);

        Assert.True(deleted);
        Assert.Null(await rig.Store.GetAsync(id));
        Assert.Contains($"DELETE /api/config/automation/config/grubbling_{id}", rig.HomeHandler.Calls.Skip(callsBefore));
    }

    [Fact]
    public async Task Delete_OfAGoal_NeverAsksHomeAssistant()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, "unused");
        var goal = new Instruction
        {
            Text = "Water heater ready by 06:30",
            Status = InstructionStatus.Paused,
            Goal = RuleFixtures.GoalFor("switch.water_heater")
        };
        await rig.Store.SaveAsync(goal);

        await rig.Service.DeleteAsync(goal.Id);

        Assert.DoesNotContain(rig.HomeHandler.Calls, call => call.StartsWith("DELETE", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Pause_IsRefused_WhileTheAutomationIsChangedByHand()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, "unused");
        var id = await SaveReadyRuleAsync(rig);
        await rig.Service.ActivateAsync(id);
        await FlagAsync(rig, id, AutomationFlags.Changed);
        var callsBefore = rig.HomeHandler.Calls.Count;

        var error = await Assert.ThrowsAsync<InstructionStateException>(() => rig.Service.PauseAsync(id));

        Assert.Equal("Choose 'Use Grubbling's version' or 'Keep the Home Assistant version' first.", error.Message);
        Assert.Equal(InstructionStatus.Active, (await rig.Store.GetAsync(id))!.Status);
        Assert.DoesNotContain(rig.HomeHandler.Calls.Skip(callsBefore), call => call.StartsWith("DELETE", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Pause_IsAllowed_WhenTheAutomationWasDeletedByHand()
    {
        // The automation is already gone, so there is nothing to keep. The pause goes through, and the delete is harmless.
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, "unused");
        var id = await SaveReadyRuleAsync(rig);
        await rig.Service.ActivateAsync(id);
        await FlagAsync(rig, id, AutomationFlags.Deleted);

        var instruction = await rig.Service.PauseAsync(id);

        Assert.Equal(InstructionStatus.Paused, instruction.Status);
    }

    [Fact]
    public async Task Pause_SendsTheDelete_EvenWhenTheLedgerHasNoEntry()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, "unused");
        var id = await SaveReadyRuleAsync(rig);
        await rig.Service.ActivateAsync(id);
        await rig.Ledger.RemoveAsync("grubbling_" + id);

        await rig.Service.PauseAsync(id);

        Assert.Contains($"DELETE /api/config/automation/config/grubbling_{id}", rig.HomeHandler.Calls);
    }

    [Fact]
    public async Task Restore_WritesGrubblingsVersionAgain_AndClearsTheFlag()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, "unused");
        var id = await SaveReadyRuleAsync(rig);
        await rig.Service.ActivateAsync(id);
        await FlagAsync(rig, id, AutomationFlags.Changed);

        var instruction = await rig.Service.RestoreAutomationAsync(id);

        Assert.Null(instruction.AutomationFlag);
        Assert.Null(instruction.AutomationError);
        Assert.Equal(InstructionStatus.Active, instruction.Status);
    }

    [Fact]
    public async Task Restore_IsRefused_WhenTheAutomationWasNotChanged()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, "unused");
        var id = await SaveReadyRuleAsync(rig);
        await rig.Service.ActivateAsync(id);

        var error = await Assert.ThrowsAsync<InstructionStateException>(() => rig.Service.RestoreAutomationAsync(id));

        Assert.Contains("has not been changed", error.Message);
    }

    [Fact]
    public async Task LetGo_RemovesTheInstruction_AndHandsTheAutomationToTheUser()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, "unused");
        var id = await SaveReadyRuleAsync(rig);
        await rig.Service.ActivateAsync(id);
        await FlagAsync(rig, id, AutomationFlags.Changed);

        await rig.Service.LetGoAutomationAsync(id);

        Assert.Null(await rig.Store.GetAsync(id));
        Assert.Contains($"POST /api/config/automation/config/grubbling_{id}", rig.HomeHandler.Calls);
    }

    // Saves a rule that is ready to switch on. The rule has nothing wrong with it, and the home has the device it uses.
    static async Task<string> SaveReadyRuleAsync(InstructionRig rig)
    {
        var instruction = new Instruction
        {
            Text = "Floor heat on at 06:30",
            Summary = "Floor heat on at 06:30",
            Status = InstructionStatus.Ready,
            Rule = RuleFixtures.ActionRule("switch.turn_on", "switch.floor_heat")
        };

        await rig.Store.SaveAsync(instruction);
        return instruction.Id;
    }

    // Sets the flag on a saved instruction, the way the sync pass does when someone changes the automation by hand.
    static async Task FlagAsync(InstructionRig rig, string id, string flag)
    {
        var instruction = (await rig.Store.GetAsync(id))!;
        instruction.AutomationFlag = flag;
        await rig.Store.SaveAsync(instruction);
    }
}
