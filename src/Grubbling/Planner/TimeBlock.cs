namespace Grubbling.Planner;

// A stretch of time the device should run, in UTC.
public sealed record TimeBlock(DateTimeOffset StartUtc, DateTimeOffset EndUtc);
