namespace Grubbling.Reviews;

// One rule run of the day (see RuleRun). FiredUtc is when the rule fired, or for a missed run, when it should have.
public sealed record RuleReview
{
    public string InstructionId { get; init; } = string.Empty;

    public string? Summary { get; init; }

    public DateTimeOffset FiredUtc { get; init; }

    public bool Missed { get; init; }

    public List<RuleActionReview> Actions { get; init; } = [];
}
