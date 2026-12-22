using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Rules;

public sealed class InstructionApplierTests
{
    [Fact]
    public void ApplyDraft_KeepsAtMostThreeQuestions()
    {
        var instruction = new Instruction();
        var draft = new DraftResult
        {
            Kind = RuleTypes.QuestionsKind,
            Questions = ["one", "two", "three", "four", "five"]
        };

        InstructionApplier.ApplyDraft(instruction, draft, TestHome.Create());

        Assert.Equal(InstructionApplier.MaxQuestions, instruction.Questions.Count);
        Assert.Equal(["one", "two", "three"], instruction.Questions);
        Assert.Equal(InstructionStatus.NeedsInfo, instruction.Status);
    }

    [Fact]
    public void ApplyDraft_CutsLongSummary_WithoutRejectingTheDraft()
    {
        var instruction = new Instruction();
        var draft = new DraftResult
        {
            Kind = RuleTypes.RuleKind,
            Summary = new string('s', 400),
            Rule = RuleFixtures.ActionRule("switch.turn_on", "switch.floor_heat")
        };

        InstructionApplier.ApplyDraft(instruction, draft, TestHome.Create());

        Assert.Equal(InstructionApplier.MaxSummaryLength, instruction.Summary!.Length);
        Assert.Equal(InstructionStatus.Ready, instruction.Status);
    }

    [Fact]
    public void ApplyDraft_KeepsShortSummary_AsWritten()
    {
        var instruction = new Instruction();
        var draft = new DraftResult
        {
            Kind = RuleTypes.RuleKind,
            Summary = "Turn the floor heat on at 06:30.",
            Rule = RuleFixtures.ActionRule("switch.turn_on", "switch.floor_heat")
        };

        InstructionApplier.ApplyDraft(instruction, draft, TestHome.Create());

        Assert.Equal("Turn the floor heat on at 06:30.", instruction.Summary);
    }

    [Fact]
    public void ApplyDraft_CopiesAdjustmentAndAssumptions_AndDropsBlankOnes()
    {
        var instruction = new Instruction();
        var draft = new DraftResult
        {
            Kind = RuleTypes.AdjustmentKind,
            Summary = "Lower the heat pump when electricity is expensive.",
            Adjustment = new Adjustment
            {
                EntityId = "climate.heat_pump",
                MinValue = 17m,
                MaxValue = 21m,
                Intent = "Save money when electricity is most expensive."
            },
            Assumptions = ["Back to 21 °C.", "   ", " Lowest 17 °C. "]
        };

        InstructionApplier.ApplyDraft(instruction, draft, TestHome.Create());

        Assert.Equal("climate.heat_pump", instruction.Adjustment!.EntityId);
        Assert.Null(instruction.Rule);
        Assert.Null(instruction.Goal);
        Assert.Equal(["Back to 21 °C.", "Lowest 17 °C."], instruction.Assumptions);
        Assert.Equal(InstructionStatus.Ready, instruction.Status);
    }

    [Fact]
    public void ApplyDraft_ClearsAdjustmentAndAssumptions_OnLaterQuestions()
    {
        var instruction = new Instruction();
        var adjustment = new DraftResult
        {
            Kind = RuleTypes.AdjustmentKind,
            Adjustment = new Adjustment { EntityId = "climate.heat_pump", MinValue = 17m, MaxValue = 21m, Intent = "Save money." },
            Assumptions = ["Back to 21 °C."]
        };
        InstructionApplier.ApplyDraft(instruction, adjustment, TestHome.Create());

        var questions = new DraftResult { Kind = RuleTypes.QuestionsKind, Questions = ["Which room is it in?"] };
        InstructionApplier.ApplyDraft(instruction, questions, TestHome.Create());

        Assert.Null(instruction.Adjustment);
        Assert.Empty(instruction.Assumptions);
        Assert.Equal(InstructionStatus.NeedsInfo, instruction.Status);
    }
}
