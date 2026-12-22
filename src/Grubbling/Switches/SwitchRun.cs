namespace Grubbling.Switches;

// One stretch a device was on: from the "on" that started it to the "off" that ended it. Minutes is whole minutes.
public sealed record SwitchRun(string EntityId, DateTimeOffset OnUtc, int Minutes, SwitchCause Cause);
