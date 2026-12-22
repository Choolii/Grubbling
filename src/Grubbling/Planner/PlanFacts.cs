namespace Grubbling.Planner;

// What the planner sees about one goal on one pass, apart from the plan it made before.
// PricesLost: a price sensor is set but its list of prices is empty right now.
// TurnOffMissing: the device is running, no turn_off is queued for it, and Grubbling has not asked for one within the
// retry time. Otherwise it would stay on.
public sealed record PlanFacts(bool PricesLost, bool TurnOffMissing, DateTimeOffset NowUtc);
