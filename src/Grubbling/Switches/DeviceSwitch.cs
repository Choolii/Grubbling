namespace Grubbling.Switches;

// One time a watched device went on or off. Stored in device-switches.json, oldest first.
public sealed record DeviceSwitch
{
    public DateTimeOffset TimeUtc { get; init; }

    public string EntityId { get; init; } = string.Empty;

    // "on" or "off" (see SwitchReading).
    public string State { get; init; } = string.Empty;

    public SwitchCause Cause { get; init; } = new(SwitchCauseKinds.Device, null, null);

    // For an "off": the whole minutes it was on, from its newest "on" (see SwitchRuns.MinutesOn). Null when that "on" is not known.
    public int? MinutesOn { get; init; }
}
