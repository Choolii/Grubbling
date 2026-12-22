namespace Grubbling.DayPlans;

// What one pass of the adjustments needs besides the devices: the home's zone, for the times in the log and the day of a
// check, and the price unit, for the prices a check is read against. Unit is null when the price sensor gives none.
public sealed record AdjustmentPass(TimeZoneInfo Zone, string? Unit);
