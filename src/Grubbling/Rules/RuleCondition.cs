namespace Grubbling.Rules;

// Something that must be true when the trigger fires. All conditions must hold for the actions to run.
// An "or" is one condition of type any, with its alternatives in AnyOf.
public sealed class RuleCondition
{
    public string Type { get; set; } = string.Empty;

    public string? EntityId { get; set; }

    // The state the entity must be in, for state conditions.
    public string? Is { get; set; }

    public decimal? Above { get; set; }

    public decimal? Below { get; set; }

    // Local times in HH:mm, for time_between conditions.
    public string? After { get; set; }

    public string? Before { get; set; }

    // The alternatives of an any condition. It holds when at least one of them does.
    public List<RuleCondition>? AnyOf { get; set; }
}
