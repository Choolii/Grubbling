namespace Grubbling.Planner;

// What every window of one goal shares: the device's name, the home's zone, the time of the plan, the prices, and whether
// the goal must run in one go. Prices are null when no price sensor is set, which is different from a sensor that has no
// prices yet. Power is null when the device's draw is not known.
public sealed record PlanContext(
    string Name,
    TimeZoneInfo Zone,
    DateTimeOffset NowUtc,
    PriceList? Prices,
    bool OneRun,
    PlanPower? Power = null);
