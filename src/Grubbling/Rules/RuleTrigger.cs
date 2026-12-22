namespace Grubbling.Rules;

// When a rule starts. Which fields are used depends on Type. The validator says which ones are required.
public sealed class RuleTrigger
{
    public string Type { get; set; } = string.Empty;

    // Local time in HH:mm, for time triggers.
    public string? At { get; set; }

    // How long after sunrise or sunset the rule starts, in minutes. Negative is before. Null means right at it.
    public int? OffsetMinutes { get; set; }

    // Null means every day.
    public List<string>? Days { get; set; }

    public string? EntityId { get; set; }

    // The state to change to, for state triggers. Null means any change.
    public string? To { get; set; }

    public decimal? Above { get; set; }

    public decimal? Below { get; set; }

    // How long the new state must have lasted before the rule runs, in minutes. Only state and numeric triggers can wait.
    // A limit such as "on for more than 2 hours" is a state trigger with this set. Null means the rule runs at once.
    public int? ForMinutes { get; set; }
}
