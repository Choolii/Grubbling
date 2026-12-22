namespace Grubbling.Checks;

// One service call of a rule run, and what the device did after it. Expected is what the device should be in, and Actual
// is what it was about 30 seconds later. Followed is null when the call is not judged, such as a notification.
public sealed record RuleRunAction
{
    public string Service { get; init; } = string.Empty;

    public string? EntityId { get; init; }

    public string? Expected { get; init; }

    public string? Actual { get; init; }

    public bool? Followed { get; init; }
}
