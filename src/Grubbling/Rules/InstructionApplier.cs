using Grubbling.HomeModel;

namespace Grubbling.Rules;

// Puts a draft or a failure onto an instruction, then checks it. Pure code: the caller loads the home and the other instructions.
public static class InstructionApplier
{
    // The AI sometimes writes more questions or a longer summary than the screen can show. The extra text is cut
    // rather than rejecting the whole answer, because the rest of it is usually good.
    public const int MaxQuestions = 3;
    public const int MaxSummaryLength = 300;

    public static void ApplyDraft(Instruction instruction, DraftResult draft, HomeSnapshot home)
    {
        if (draft.Kind == RuleTypes.QuestionsKind)
        {
            ApplyQuestions(instruction, draft.Questions ?? []);
            return;
        }

        ApplyPlan(instruction, draft, home);
    }

    // A failed answer leaves the instruction invalid, with the reason as its only problem. The user can redraft it.
    public static void ApplyFailure(Instruction instruction, string reason)
    {
        ClearDraft(instruction);
        instruction.Status = InstructionStatus.Invalid;
        instruction.Problems = [reason];
    }

    // Checks the instruction against the home as it is now. Activation runs this again, because devices can change.
    // Conflicts with other instructions are not stored here: they change whenever another instruction does, so they are
    // worked out when the instruction is read (see InstructionService).
    public static void Recheck(Instruction instruction, HomeSnapshot home)
    {
        var (problems, warnings) = InstructionValidator.Check(instruction, home);

        instruction.Problems = problems;
        instruction.Warnings = warnings;
    }

    static void ApplyQuestions(Instruction instruction, List<string> questions)
    {
        ClearDraft(instruction);
        instruction.Status = InstructionStatus.NeedsInfo;
        instruction.Questions = questions
            .Where(question => !string.IsNullOrWhiteSpace(question))
            .Select(question => question.Trim())
            .Take(MaxQuestions)
            .ToList();
    }

    static void ApplyPlan(Instruction instruction, DraftResult draft, HomeSnapshot home)
    {
        ClearDraft(instruction);
        instruction.Summary = Truncate(draft.Summary, MaxSummaryLength);

        // Only the part the draft is about is kept, so a stray second part cannot reach the planner.
        instruction.Rule = draft.Kind == RuleTypes.RuleKind ? draft.Rule : null;
        instruction.Goal = draft.Kind == RuleTypes.GoalKind ? draft.Goal : null;
        instruction.Adjustment = draft.Kind == RuleTypes.AdjustmentKind ? draft.Adjustment : null;
        instruction.AiDecision = draft.Kind == RuleTypes.AiDecisionKind ? draft.AiDecision : null;
        instruction.PreviewOnly &= instruction.Rule is not null || instruction.Goal is not null;
        instruction.Assumptions = CleanAssumptions(draft.Assumptions);

        Recheck(instruction, home);
        instruction.Status = instruction.Problems.Count == 0 ? InstructionStatus.Ready : InstructionStatus.Invalid;
    }

    static string? Truncate(string? text, int maxLength)
    {
        if (text is null || text.Length <= maxLength)
        {
            return text;
        }

        return text[..maxLength].TrimEnd();
    }

    // A blank line would show as an empty row on the card, so it is dropped. A missing list means nothing was assumed.
    static List<string> CleanAssumptions(List<string>? assumptions)
    {
        return (assumptions ?? [])
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .Select(line => line.Trim())
            .ToList();
    }

    // Everything a new draft replaces. The text and the conversation are kept.
    static void ClearDraft(Instruction instruction)
    {
        instruction.Questions = [];
        instruction.Summary = null;
        instruction.Rule = null;
        instruction.Goal = null;
        instruction.Adjustment = null;
        instruction.AiDecision = null;
        instruction.Assumptions = [];
        instruction.Problems = [];
        instruction.Warnings = [];
    }
}
