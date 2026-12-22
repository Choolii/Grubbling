namespace Grubbling.Executor;

// A device the user changed by hand. Grubbling leaves it alone until UntilUtc has passed.
public sealed record ManualOverride
{
    public string EntityId { get; init; } = string.Empty;

    public DateTimeOffset UntilUtc { get; init; }

    // When the override began. Null in a file written before this was kept.
    public DateTimeOffset? StartedUtc { get; init; }
}
