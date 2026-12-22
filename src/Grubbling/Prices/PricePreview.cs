using Grubbling.HomeAssistant;
using Grubbling.Planner;

namespace Grubbling.Prices;

// What the user reads before a recipe is saved: how many prices there are, how long each lasts, the range, and whether
// the price now matches the sensor. Times are UTC, and the page shows them in the home's zone.
public sealed record PricePreview(
    int SlotCount,
    int SlotMinutes,
    DateTimeOffset FirstUtc,
    DateTimeOffset LastUtc,
    decimal Min,
    decimal Max,
    string? Unit,
    decimal? NowPrice,
    string? SensorState,
    bool? Matches,
    string Description,

    // A line for the user about how the recipe was learned, such as that the documentation helped. Null when nothing needs saying.
    string? Note = null)
{
    // Only called after PriceProof passed, so the list has at least one slot.
    public static PricePreview Of(PriceList prices, EntityState? sensor, DateTimeOffset nowUtc, string description)
    {
        var first = prices.Slots[0];
        var last = prices.Slots[^1];
        var now = PriceProof.SlotAt(prices.Slots, nowUtc);

        return new PricePreview(
            SlotCount: prices.Slots.Count,
            SlotMinutes: (int)(first.EndUtc - first.StartUtc).TotalMinutes,
            FirstUtc: first.StartUtc,
            LastUtc: last.StartUtc,
            Min: prices.Slots.Min(slot => slot.Price),
            Max: prices.Slots.Max(slot => slot.Price),
            Unit: prices.Unit,
            NowPrice: now?.Price,
            SensorState: sensor?.State,
            Matches: PriceProof.MatchesSensor(sensor, prices.Slots, nowUtc),
            Description: description);
    }
}
