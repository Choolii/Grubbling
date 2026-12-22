namespace Grubbling.Planner;

// A stretch of time the device should run. Reason is the one line the user reads for the turn_on in the log.
public sealed record PlannedBlock(DateTimeOffset StartUtc, DateTimeOffset EndUtc, string Reason);
