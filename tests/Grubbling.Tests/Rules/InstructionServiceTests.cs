using Grubbling.Executor;
using Grubbling.Llm;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Rules;

public sealed class InstructionServiceTests
{
    [Fact]
    public async Task CreateAsync_ReturnsReady_ForValidRule()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.FloorHeatRule);

        var created = await rig.Service.CreateAsync("Floor heat on at 06:30");

        Assert.Equal(InstructionStatus.Ready, created.Status);
        Assert.Empty(created.Problems);
        Assert.NotNull(created.Rule);
        var saved = await rig.Store.GetAsync(created.Id);
        Assert.Equal(InstructionStatus.Ready, saved!.Status);
    }

    [Fact]
    public async Task CreateAsync_SetsDraftedBy_ToTheModelThatDrafted()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.FloorHeatRule);

        var created = await rig.Service.CreateAsync("Floor heat on at 06:30");

        Assert.Equal("Test AI · test-model", created.DraftedBy);
        var saved = await rig.Store.GetAsync(created.Id);
        Assert.Equal("Test AI · test-model", saved!.DraftedBy);
    }

    [Fact]
    public async Task CreateAsync_DraftedBy_NamesTheReasoningLevel_WhenOneIsSet()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.FloorHeatRule);
        await rig.Providers.UpdateModelAsync(rig.Model.Id, new ModelForm("test-model", null, "high", null));

        var created = await rig.Service.CreateAsync("Floor heat on at 06:30");

        Assert.Equal("Test AI · test-model · high", created.DraftedBy);
    }

    [Fact]
    public async Task CreateAsync_KeepsOneRun_ThroughValidationAndStorage()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.OneRunWaterHeaterGoal);

        var created = await rig.Service.CreateAsync("Run the water heater in one go before 07:00");

        Assert.Equal(InstructionStatus.Ready, created.Status);
        Assert.Empty(created.Problems);
        Assert.True(created.Goal!.OneRun);
        var saved = await rig.Store.GetAsync(created.Id);
        Assert.True(saved!.Goal!.OneRun);
    }

    [Fact]
    public async Task CreateAsync_UsesTheNamedModel_WhenOneIsGiven()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.FloorHeatRule);
        var other = await rig.Providers.AddProviderWithModelAsync("Other", "http://other.test/v1", "other-model");

        var created = await rig.Service.CreateAsync("Floor heat on at 06:30", other.Id);

        Assert.Equal("Other · other-model", created.DraftedBy);
        Assert.Contains("\"model\":\"other-model\"", rig.LlmHandler.Body);
    }

    [Fact]
    public async Task CreateAsync_DraftsWithTheDraftingModel_EvenWhenAnotherModelLearns()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.FloorHeatRule);
        var learning = await rig.Providers.AddProviderWithModelAsync("Other", "http://other.test/v1", "learn-model");
        await rig.Providers.SetJobsAsync(rig.Model.Id, learning.Id);

        var created = await rig.Service.CreateAsync("Floor heat on at 06:30");

        Assert.Equal("Test AI · test-model", created.DraftedBy);
        Assert.Contains("\"model\":\"test-model\"", rig.LlmHandler.Body);
        Assert.DoesNotContain("learn-model", rig.LlmHandler.Body);
    }

    [Fact]
    public async Task CreateAsync_Throws_WhenTheNamedModelDoesNotExist()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.FloorHeatRule);

        await Assert.ThrowsAsync<InstructionInputException>(
            () => rig.Service.CreateAsync("Floor heat on at 06:30", "missing1"));
    }

    [Fact]
    public async Task CreateAsync_Throws_AndSavesNothing_WhenNoModelIsSet()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.FloorHeatRule);
        await rig.Providers.DeleteModelAsync(rig.Model.Id);

        await Assert.ThrowsAsync<NoAiProviderException>(
            () => rig.Service.CreateAsync("Floor heat on at 06:30"));

        Assert.Empty(await rig.Store.ListAsync());
    }

    [Fact]
    public async Task AnswerAsync_KeepsTheModelThatDrafted_WhenItStillExists()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.OneQuestion, DraftReplies.FloorHeatRule);
        var other = await rig.Providers.AddProviderWithModelAsync("Other", "http://other.test/v1", "other-model");
        var created = await rig.Service.CreateAsync("Heat the floor", other.Id);

        var answered = await rig.Service.AnswerAsync(created.Id, "The floor one");

        Assert.Equal(other.Id, answered.ProviderId);
        Assert.Equal("Other · other-model", answered.DraftedBy);
        Assert.Contains("\"model\":\"other-model\"", rig.LlmHandler.Body);
    }

    [Fact]
    public async Task AnswerAsync_UsesTheDraftingModel_WhenTheModelThatDraftedWasDeleted()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.OneQuestion, DraftReplies.FloorHeatRule);
        var other = await rig.Providers.AddProviderWithModelAsync("Other", "http://other.test/v1", "other-model");
        var created = await rig.Service.CreateAsync("Heat the floor", other.Id);
        await rig.Providers.DeleteModelAsync(other.Id);

        var answered = await rig.Service.AnswerAsync(created.Id, "The floor one");

        Assert.Equal(rig.Model.Id, answered.ProviderId);
        Assert.Equal("Test AI · test-model", answered.DraftedBy);
        Assert.Contains("\"model\":\"test-model\"", rig.LlmHandler.Body);
    }

    [Fact]
    public async Task RedraftAsync_KeepsTheModelThatDrafted_WhenItStillExists()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.FloorHeatRule, DraftReplies.FloorHeatRule);
        var other = await rig.Providers.AddProviderWithModelAsync("Other", "http://other.test/v1", "other-model");
        var created = await rig.Service.CreateAsync("Floor heat on at 06:30", other.Id);

        var redrafted = await rig.Service.RedraftAsync(created.Id, "Floor heat on at 07:00");

        Assert.Equal(other.Id, redrafted.ProviderId);
        Assert.Equal("Other · other-model", redrafted.DraftedBy);
        Assert.Contains("\"model\":\"other-model\"", rig.LlmHandler.Body);
    }

    [Fact]
    public async Task RedraftAsync_UsesTheDraftingModel_WhenTheModelThatDraftedWasDeleted()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.FloorHeatRule, DraftReplies.FloorHeatRule);
        var other = await rig.Providers.AddProviderWithModelAsync("Other", "http://other.test/v1", "other-model");
        var created = await rig.Service.CreateAsync("Floor heat on at 06:30", other.Id);
        await rig.Providers.DeleteModelAsync(other.Id);

        var redrafted = await rig.Service.RedraftAsync(created.Id, "Floor heat on at 07:00");

        Assert.Equal(rig.Model.Id, redrafted.ProviderId);
        Assert.Equal("Test AI · test-model", redrafted.DraftedBy);
    }

    [Fact]
    public async Task CreateAsync_ReturnsNeedsInfo_ForQuestions()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.OneQuestion);

        var created = await rig.Service.CreateAsync("Heat it in the morning");

        Assert.Equal(InstructionStatus.NeedsInfo, created.Status);
        Assert.Equal("Which heater do you mean?", Assert.Single(created.Questions));
        Assert.Null(created.Rule);
    }

    [Fact]
    public async Task CreateAsync_ReturnsInvalid_ForProtectedDevice()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.ProtectedLockRule);

        var created = await rig.Service.CreateAsync("Unlock the garage at 06:30");

        Assert.Equal(InstructionStatus.Invalid, created.Status);
        Assert.Contains("lock.garage is protected, so Grubbling will not change it.", created.Problems);
    }

    [Fact]
    public async Task CreateAsync_ReturnsInvalidWithReason_WhenAnswersCannotBeRead()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, "not json", "still not json");

        var created = await rig.Service.CreateAsync("Floor heat on at 06:30");

        Assert.Equal(InstructionStatus.Invalid, created.Status);
        Assert.StartsWith("The AI's answer could not be read: ", Assert.Single(created.Problems));
    }

    [Fact]
    public async Task AnswerAsync_TurnsNeedsInfoIntoReady_AndSendsTheConversation()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.TwoQuestions, DraftReplies.FloorHeatRule);
        var created = await rig.Service.CreateAsync("Heat the floor");

        var answered = await rig.Service.AnswerAsync(created.Id, "The floor one, at 06:30");

        Assert.Equal(InstructionStatus.Ready, answered.Status);
        var sent = rig.SentMessages();
        Assert.Equal(4, sent.Count);
        Assert.Equal(("user", "Heat the floor"), sent[1]);
        Assert.Equal(("assistant", "Which heater do you mean?\nAt what time should it be ready?"), sent[2]);
        Assert.Equal(("user", "The floor one, at 06:30"), sent[3]);
    }

    [Fact]
    public async Task AnswerAsync_Throws_WhenInstructionIsNotWaitingForAnswers()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.FloorHeatRule);
        var created = await rig.Service.CreateAsync("Floor heat on at 06:30");

        var error = await Assert.ThrowsAsync<InstructionStateException>(
            () => rig.Service.AnswerAsync(created.Id, "Yes"));

        Assert.Equal("Cannot answer an instruction that is ready.", error.Message);
    }

    [Fact]
    public async Task ActivateAsync_RechecksAgainstTheHome_AndBecomesInvalid_WhenDeviceIsGone()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.FloorHeatRule);
        var created = await rig.Service.CreateAsync("Floor heat on at 06:30");
        rig.States.Replace(InstructionRig.HomeStatesWithoutFloorHeat);

        var activated = await rig.Service.ActivateAsync(created.Id);

        Assert.Equal(InstructionStatus.Invalid, activated.Status);
        Assert.Contains("switch.floor_heat is not a device in your home.", activated.Problems);
    }

    [Fact]
    public async Task ActivateAsync_BecomesActive_WhenStillValid()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.FloorHeatRule);
        var created = await rig.Service.CreateAsync("Floor heat on at 06:30");

        var activated = await rig.Service.ActivateAsync(created.Id);

        Assert.Equal(InstructionStatus.Active, activated.Status);
    }

    [Fact]
    public async Task PauseAsync_And_DeleteAsync_TakeTheInstructionsPlannedActionsOff_ThePlan()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.FloorHeatRule);
        var paused = new Instruction { Status = InstructionStatus.Active };
        var deleted = new Instruction { Status = InstructionStatus.Paused };
        await rig.Store.SaveAsync(paused);
        await rig.Store.SaveAsync(deleted);
        var plan = new PlanQueue(rig.Settings);
        await plan.ReplaceForInstructionAsync(paused.Id, [Planned(paused.Id)]);
        await plan.ReplaceForInstructionAsync(deleted.Id, [Planned(deleted.Id)]);

        await rig.Service.PauseAsync(paused.Id);
        await rig.Service.DeleteAsync(deleted.Id);

        Assert.Empty(await plan.ListAsync());
    }

    static PlannedAction Planned(string instructionId)
    {
        return new PlannedAction
        {
            InstructionId = instructionId,
            AtUtc = DateTimeOffset.UtcNow.AddHours(1),
            Service = "switch.turn_on",
            EntityId = "switch.floor_heat",
            Reason = "later"
        };
    }

    [Fact]
    public async Task PauseAsync_MovesActiveToPaused_AndRejectsOtherStates()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.FloorHeatRule);
        var created = await rig.Service.CreateAsync("Floor heat on at 06:30");

        await Assert.ThrowsAsync<InstructionStateException>(() => rig.Service.PauseAsync(created.Id));

        await rig.Service.ActivateAsync(created.Id);
        var paused = await rig.Service.PauseAsync(created.Id);

        Assert.Equal(InstructionStatus.Paused, paused.Status);
    }

    [Fact]
    public async Task RedraftAsync_ReplacesTextAndConversation()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.OneQuestion, DraftReplies.FloorHeatRule);
        var created = await rig.Service.CreateAsync("Heat the floor");

        var redrafted = await rig.Service.RedraftAsync(created.Id, "Floor heat on at 06:30");

        Assert.Equal(InstructionStatus.Ready, redrafted.Status);
        Assert.Equal("Floor heat on at 06:30", redrafted.Text);
        var message = Assert.Single(redrafted.Conversation);
        Assert.Equal("Floor heat on at 06:30", message.Content);
        Assert.Equal(2, rig.SentMessages().Count);
    }

    [Fact]
    public async Task RedraftAsync_Throws_WhenActive()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.FloorHeatRule);
        var created = await rig.Service.CreateAsync("Floor heat on at 06:30");
        await rig.Service.ActivateAsync(created.Id);

        await Assert.ThrowsAsync<InstructionStateException>(
            () => rig.Service.RedraftAsync(created.Id, "Floor heat on at 07:00"));
    }

    [Fact]
    public async Task CreateAsync_WarnsAboutConflict_WhenAnotherReadyInstructionChangesTheSameSwitch()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.FloorHeatRule, DraftReplies.FloorHeatRule);
        var first = await rig.Service.CreateAsync("Floor heat on at 06:30");

        var second = await rig.Service.CreateAsync("Floor heat on again at 06:30");

        Assert.Equal(InstructionStatus.Ready, second.Status);
        Assert.Contains(second.Warnings, warning => warning.Contains("switch.floor_heat") && warning.Contains(first.Summary!));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task CreateAsync_Throws_WhenTextIsBlank(string text)
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.FloorHeatRule);

        await Assert.ThrowsAsync<InstructionInputException>(() => rig.Service.CreateAsync(text));
    }

    [Fact]
    public async Task CreateAsync_Throws_WhenTextIsLongerThanTheLimit()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.FloorHeatRule);

        await Assert.ThrowsAsync<InstructionInputException>(
            () => rig.Service.CreateAsync(new string('x', InstructionService.MaxTextLength + 1)));
    }

    [Fact]
    public async Task GetAndActivate_Throw_NotFound_ForUnknownId()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.FloorHeatRule);

        await Assert.ThrowsAsync<InstructionNotFoundException>(() => rig.Service.GetAsync("missing1"));
        await Assert.ThrowsAsync<InstructionNotFoundException>(() => rig.Service.ActivateAsync("missing1"));
    }

    [Fact]
    public async Task DeleteAsync_RefusesActive_RemovesReady_AndReturnsFalseForUnknown()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.FloorHeatRule, DraftReplies.FloorHeatRule);
        var active = await rig.Service.CreateAsync("Floor heat on at 06:30");
        await rig.Service.ActivateAsync(active.Id);
        var ready = await rig.Service.CreateAsync("Floor heat on at 07:00");

        await Assert.ThrowsAsync<InstructionStateException>(() => rig.Service.DeleteAsync(active.Id));
        var removed = await rig.Service.DeleteAsync(ready.Id);
        var unknown = await rig.Service.DeleteAsync("missing1");

        Assert.True(removed);
        Assert.False(unknown);
        Assert.Null(await rig.Store.GetAsync(ready.Id));
    }

    [Fact]
    public async Task RedraftAsync_Conflicts_WhenPausedWhileTheAiIsAnswering_AndPauseWins()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.FloorHeatRule, DraftReplies.FloorHeatRule);
        var created = await rig.Service.CreateAsync("Floor heat on at 06:30");

        // While the redraft waits for the AI, the user activates and pauses the same instruction.
        rig.LlmHandler.BeforeResponse = async () =>
        {
            await rig.Service.ActivateAsync(created.Id);
            await rig.Service.PauseAsync(created.Id);
        };

        await Assert.ThrowsAsync<InstructionConflictException>(
            () => rig.Service.RedraftAsync(created.Id, "Floor heat on at 07:00"));

        var stored = await rig.Store.GetAsync(created.Id);
        Assert.Equal(InstructionStatus.Paused, stored!.Status);
        Assert.Equal("Floor heat on at 06:30", stored.Text);
    }

    [Fact]
    public async Task RedraftAsync_DoesNotRecreate_WhenDeletedWhileTheAiIsAnswering()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.FloorHeatRule, DraftReplies.FloorHeatRule);
        var created = await rig.Service.CreateAsync("Floor heat on at 06:30");

        rig.LlmHandler.BeforeResponse = async () =>
        {
            await rig.Service.DeleteAsync(created.Id);
        };

        await Assert.ThrowsAsync<InstructionConflictException>(
            () => rig.Service.RedraftAsync(created.Id, "Floor heat on at 07:00"));

        Assert.Null(await rig.Store.GetAsync(created.Id));
    }
}
