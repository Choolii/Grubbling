namespace Grubbling.Checks;

// One time a rule ran, or a time rule that did not run when it should have. Stored in rule-runs.json.
public sealed record RuleRun
{
    public string InstructionId { get; init; } = string.Empty;

    // When Home Assistant reported the run. For a missed run, the time the rule should have run.
    public DateTimeOffset FiredUtc { get; init; }

    // The context of the run in Home Assistant. Null for a missed run, which has no context.
    public string? ContextId { get; init; }

    // Dry run calls no device, so the devices are not judged (see RuleFollowThrough).
    public bool DryRun { get; init; }

    public string? BlockedBy { get; init; }

    // True when a time rule with no conditions did not run within five minutes of its trigger time.
    public bool Missed { get; init; }

    // One entry per service call of the rule. Empty for a missed run.
    public List<RuleRunAction> Actions { get; init; } = [];
}
