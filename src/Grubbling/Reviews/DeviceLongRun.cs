using Grubbling.Switches;

namespace Grubbling.Reviews;

// The longest run of one device on the day, when it stood out (see LongRuns). Cause is what turned the device on.
public sealed record DeviceLongRun(string EntityId, string? Name, DateTimeOffset OnUtc, int Minutes, SwitchCause Cause);
