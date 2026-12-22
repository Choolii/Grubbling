namespace Grubbling.Rules;

// The answer the drafting prompt gives: questions, a rule, a goal or an adjustment. Kind says which one is filled in.
public sealed class DraftResult
{
    // One of RuleTypes.RuleKind, GoalKind, AdjustmentKind or QuestionsKind.
    public string Kind { get; set; } = string.Empty;

    public string? Summary { get; set; }

    public List<string>? Questions { get; set; }

    public Rule? Rule { get; set; }

    public Goal? Goal { get; set; }

    public Adjustment? Adjustment { get; set; }

    public AiDecision? AiDecision { get; set; }

    // The values the AI took from the home or chose itself, one short line each. Questions have none.
    public List<string>? Assumptions { get; set; }
}
