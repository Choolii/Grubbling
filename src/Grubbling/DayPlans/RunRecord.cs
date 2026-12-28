namespace Grubbling.DayPlans;

// What Grubbling did last with a device that runs in turns (see AdjustmentRuns). One record per device, kept in runs.json,
// so a run is still ended after a restart, and the rest after a run is still kept.
public sealed record RunRecord
{
    public string InstructionId { get; init; } = string.Empty;

    public string EntityId { get; init; } = string.Empty;

    // True while a run Grubbling started is going. False once it ended, or a person took the device over.
    public bool IsOn { get; init; }

    // When the run began, or when it ended. The limit is counted from the first, the rest from the second.
    public DateTimeOffset SinceUtc { get; init; }

    // The run lies in a stretch the plan calls cheap, so it may be longer.
    public bool Cheap { get; init; }

    // A run code started by itself, because the temperature fell under the floor with no run planned.
    public bool IsSafety { get; init; }

    // When code started a run by itself in the last day (see RunSwitcher.OwnStartsKept). The day plan reads it, so it can
    // plan those runs in cheaper hours instead.
    public List<DateTimeOffset> OwnStartsUtc { get; init; } = [];

    // When a call last failed. The device is left alone until the retry time (see RunSwitcher.RetryAfter).
    public DateTimeOffset? LastTryUtc { get; init; }
}
