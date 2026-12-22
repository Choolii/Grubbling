namespace Grubbling.Executor;

// A stretch of time a plan chose for a device to run. The Timeline draws these on a price strip.
public sealed record LogBlock(DateTimeOffset StartUtc, DateTimeOffset EndUtc);
