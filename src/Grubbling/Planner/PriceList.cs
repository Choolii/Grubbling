namespace Grubbling.Planner;

// The prices from the price sensor, sorted by start with no repeated start. Unit is the name shown next to a price,
// such as SEK/kWh, or null when the sensor does not name one. ReadFailed is set when Home Assistant or the price service
// did not answer, so the list is empty for a reason that is an outage, not a changed format.
public sealed record PriceList(List<PriceSlot> Slots, string? Unit, bool ReadFailed = false);
