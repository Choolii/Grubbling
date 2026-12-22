namespace Grubbling.Planner;

// What another device will draw during one of its planned runs: another goal's, or one the day plan switches on.
public sealed record PlannedLoad(DateTimeOffset StartUtc, DateTimeOffset EndUtc, decimal PowerKw, bool FromDayPlan = false);
