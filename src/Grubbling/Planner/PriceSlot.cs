namespace Grubbling.Planner;

// One price for one stretch of time, such as an hour or a quarter of an hour. Times are UTC, so slots from any zone compare the same way.
public sealed record PriceSlot(DateTimeOffset StartUtc, DateTimeOffset EndUtc, decimal Price);
