using Grubbling.Llm;
using Grubbling.Reviews;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Rules;

public sealed class InstructionDrafterTests
{
    [Fact]
    public async Task DraftAsync_ReturnsRule_ForValidRuleReply()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.FloorHeatRule);

        var draft = await rig.Drafter.DraftAsync(rig.DraftModel, Ask("Floor heat on at 06:30"), await rig.Overview.BuildAsync());

        Assert.Equal(RuleTypes.RuleKind, draft.Kind);
        Assert.Equal("switch.floor_heat", draft.Rule!.Actions![0].EntityId);
    }

    [Fact]
    public async Task DraftAsync_ReturnsGoal_ForValidGoalReply()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.WaterHeaterGoal);

        var draft = await rig.Drafter.DraftAsync(rig.DraftModel, Ask("Hot water before 06:30, as cheap as possible"), await rig.Overview.BuildAsync());

        Assert.Equal(RuleTypes.GoalKind, draft.Kind);
        Assert.Equal(2.0m, draft.Goal!.RunHours);
    }

    [Fact]
    public async Task DraftAsync_ReturnsQuestions_ForQuestionsReply()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.TwoQuestions);

        var draft = await rig.Drafter.DraftAsync(rig.DraftModel, Ask("Heat it in the morning"), await rig.Overview.BuildAsync());

        Assert.Equal(RuleTypes.QuestionsKind, draft.Kind);
        Assert.Equal(2, draft.Questions!.Count);
    }

    [Fact]
    public async Task DraftAsync_RetriesOnce_WithTheParserMessage_WhenReplyIsNotJson()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, "not json", DraftReplies.FloorHeatRule);

        var draft = await rig.Drafter.DraftAsync(rig.DraftModel, Ask("Floor heat on at 06:30"), await rig.Overview.BuildAsync());

        Assert.Equal(RuleTypes.RuleKind, draft.Kind);
        var sent = rig.SentMessages();
        Assert.Equal("assistant", sent[^2].Role);
        Assert.Equal("not json", sent[^2].Content);
        Assert.Equal("user", sent[^1].Role);
        Assert.StartsWith("Your answer could not be used: ", sent[^1].Content);
        Assert.DoesNotContain("it is not a JSON object", sent[^1].Content);
    }

    [Fact]
    public async Task DraftAsync_ThrowsHttpFailure_WhenContentIsBlank()
    {
        // A blank message is the provider misbehaving. The client reports it as an HTTP failure, not as a bad draft.
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, "   ", DraftReplies.FloorHeatRule);
        var home = await rig.Overview.BuildAsync();

        var error = await Assert.ThrowsAsync<System.Net.Http.HttpRequestException>(
            () => rig.Drafter.DraftAsync(rig.DraftModel, Ask("Floor heat on at 06:30"), home));

        Assert.Contains("no message content", error.Message);
    }

    [Fact]
    public async Task DraftAsync_RetriesOnce_WhenReplyHoldsOnlyAThinkBlock()
    {
        // The content is not blank, but nothing is left once the reasoning is removed. That is a broken reply.
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, "<think>only thinking, no answer</think>", DraftReplies.FloorHeatRule);

        var draft = await rig.Drafter.DraftAsync(rig.DraftModel, Ask("Floor heat on at 06:30"), await rig.Overview.BuildAsync());

        Assert.Equal(RuleTypes.RuleKind, draft.Kind);
        Assert.Equal(4, rig.SentMessages().Count);
        Assert.Contains("the reply is empty", rig.SentMessages()[^1].Content);
    }

    [Fact]
    public async Task DraftAsync_AcceptsFencedJson_WithoutRetrying()
    {
        using var folder = new TempDirectory();
        var fenced = "```json\n" + DraftReplies.FloorHeatRule + "\n```";
        var rig = new InstructionRig(folder, fenced);

        var draft = await rig.Drafter.DraftAsync(rig.DraftModel, Ask("Floor heat on at 06:30"), await rig.Overview.BuildAsync());

        Assert.Equal(RuleTypes.RuleKind, draft.Kind);
        Assert.Equal(2, rig.SentMessages().Count);
    }

    [Theory]
    [InlineData("{\"kind\":\"rule\"}")]
    [InlineData("{\"kind\":\"goal\"}")]
    [InlineData("{\"kind\":\"questions\",\"questions\":[]}")]
    [InlineData("{\"kind\":\"other\"}")]
    public async Task DraftAsync_RetriesOnce_WhenShapeDoesNotMatchKind(string wrongShape)
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, wrongShape, DraftReplies.FloorHeatRule);

        var draft = await rig.Drafter.DraftAsync(rig.DraftModel, Ask("Floor heat on at 06:30"), await rig.Overview.BuildAsync());

        Assert.Equal(RuleTypes.RuleKind, draft.Kind);
    }

    [Fact]
    public async Task DraftAsync_Throws_WithParserReason_WhenBothAnswersAreBroken()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, "not json", "still not json");

        var home = await rig.Overview.BuildAsync();
        var error = await Assert.ThrowsAsync<DraftFailedException>(
            () => rig.Drafter.DraftAsync(rig.DraftModel, Ask("Floor heat"), home));

        Assert.False(string.IsNullOrWhiteSpace(error.Message));
        Assert.NotEqual("it is not a JSON object", error.Message);
    }

    [Fact]
    public async Task DraftAsync_SendsTheHomeAndLocalTime_InTheSystemPrompt()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.FloorHeatRule);

        await rig.Drafter.DraftAsync(rig.DraftModel, Ask("Floor heat on at 06:30"), await rig.Overview.BuildAsync());

        var system = rig.SentMessages()[0];
        Assert.Equal("system", system.Role);
        Assert.Contains("- switch.floor_heat \"Floor heating\" (off)", system.Content);
        Assert.Contains("Local time: 2026-11-06 11:00 Friday", system.Content);
    }

    static List<ChatMessage> Ask(string text)
    {
        return [ChatMessage.User(text)];
    }

    [Fact]
    public async Task DraftAsync_ReturnsAdjustment_WithItsAssumptions()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.HeatPumpAdjustment);

        var draft = await rig.Drafter.DraftAsync(rig.DraftModel, Ask("Lower the heat pump when electricity is expensive"), await rig.Overview.BuildAsync());

        Assert.Equal(RuleTypes.AdjustmentKind, draft.Kind);
        Assert.Equal("climate.luftvarmepump", draft.Adjustment!.EntityId);
        Assert.Equal(20m, draft.Adjustment.GuardBelow);
        Assert.Equal(["Back to the setting the heat pump has when a change starts (21 °C now)."], draft.Assumptions);
    }

    // The water tank is in the home the draft sees, and the draft goes through the same checks the app runs on it.
    [Fact]
    public async Task DraftAsync_ReturnsWaterHeaterAdjustment_ThatPassesTheChecks()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.WaterHeaterAdjustment);
        rig.States.Replace(WaterTankStates);
        var home = await rig.Overview.BuildAsync();

        var draft = await rig.Drafter.DraftAsync(rig.DraftModel, Ask("Heat the water when it is cheap, but ready at 06:30 and 18:00"), home);

        var adjustment = draft.Adjustment!;
        Assert.Equal(["06:30", "18:00"], adjustment.ReadyBy);
        Assert.Equal(45m, adjustment.ReadyAtLeast);
        Assert.Empty(adjustment.GuardSensorIds);
        var (problems, _) = InstructionValidator.Check(new Instruction { Adjustment = adjustment }, home);
        Assert.Empty(problems);
    }

    const string WaterTankStates = """
        [
          { "entity_id": "water_heater.varmvattenberedare", "state": "electric", "attributes": { "friendly_name": "Hot water tank", "temperature": 48, "current_temperature": 47, "min_temp": 30, "max_temp": 60 } }
        ]
        """;

    [Fact]
    public async Task DraftAsync_RetriesOnce_WhenAdjustmentHasNoAdjustmentObject()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.AdjustmentWithoutObject, DraftReplies.HeatPumpAdjustment);

        var draft = await rig.Drafter.DraftAsync(rig.DraftModel, Ask("Lower the heat pump when electricity is expensive"), await rig.Overview.BuildAsync());

        Assert.Equal(RuleTypes.AdjustmentKind, draft.Kind);
        Assert.Equal(4, rig.SentMessages().Count);
        Assert.StartsWith("Your answer could not be used: adjustment needs an adjustment object", rig.SentMessages()[^1].Content);
    }

    [Fact]
    public async Task DraftAsync_SendsTheRecentHistory_InTheSystemPrompt()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.FloorHeatRule);
        var reviews = new DayReviewStore(rig.Settings);
        await reviews.SaveDayAsync(new DayReview
        {
            Day = new DateOnly(2026, 11, 5),
            Goals = [new GoalReview { InstructionId = "abc12345", EntityId = "switch.floor_heat", Met = true, NeededHours = 1m, RanHours = 1m }],
            Score = "1 of 1 goals met · no problems",
            AiNote = "Floor heat ran on time."
        }, new DateOnly(2026, 11, 6));

        await rig.Drafter.DraftAsync(rig.DraftModel, Ask("Floor heat on at 06:30"), await rig.Overview.BuildAsync());

        var system = rig.SentMessages()[0].Content;
        Assert.Contains("- switch.floor_heat: 1 of 1 deadlines met", system);
        Assert.Contains("- 2026-11-05: Floor heat ran on time.", system);
    }
}
