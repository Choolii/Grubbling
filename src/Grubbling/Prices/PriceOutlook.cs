using Grubbling.HomeModel;
using Grubbling.Planner;

namespace Grubbling.Prices;

// The forecast after the published prices, in the same unit as they are, so one chart can show both.
public sealed record ForecastSlots(string? Unit, List<PriceSlot> Slots);

// Puts the saved forecast next to the published prices. Everywhere else the two stay apart, because their units can
// differ. Drawn on one axis they must not, so a forecast that cannot be put in the price unit is left out.
// Transient: it holds the typed HTTP clients.
public sealed class PriceOutlook(PriceSource source, PriceForecasts forecasts, HomeStore store, HomeClock clock)
{
    // The longest slot a point is taken to cover, so a point that is missing leaves a gap and not one long price.
    static readonly TimeSpan LongestSlot = TimeSpan.FromHours(1);

    // Only used for a forecast of one single point, which has no neighbour to tell its length.
    static readonly TimeSpan LoneSlot = TimeSpan.FromMinutes(15);

    public async Task<ForecastSlots> ReadAsync(CancellationToken ct = default)
    {
        var prices = await source.ReadAsync(ct);
        var none = new ForecastSlots(prices?.Unit, []);
        if (prices is null || prices.Slots.Count == 0)
        {
            return none;
        }

        var zone = await clock.TryZoneAsync(ct);
        if (zone is null)
        {
            return none;
        }

        var forecast = await forecasts.ReadSavedAsync(zone, ct);
        if (forecast is null)
        {
            return none;
        }

        var factor = UnitFactor(forecast.Source.Unit, prices.Unit);
        if (factor is null)
        {
            return none;
        }

        // The unit is changed before the fees, because the fees are given in the price unit.
        var home = await store.LoadAsync(ct);
        var converted = forecast.Points.Select(point => point with { Price = point.Price * factor.Value }).ToList();
        var points = PriceFees.Add(converted, home.Energy, zone);

        var publishedEndUtc = prices.Slots.Max(slot => slot.EndUtc);
        return none with { Slots = SlotsAfter(points, publishedEndUtc) };
    }

    // What a forecast number is multiplied by to be in the price unit. Null when that cannot be known, such as a price in
    // euro against a forecast in öre: there is no exchange rate here, and a guessed one would draw made-up prices.
    static decimal? UnitFactor(string? from, string? to)
    {
        if (from is null || to is null)
        {
            return null;
        }

        if (string.Equals(from, to, StringComparison.OrdinalIgnoreCase))
        {
            return 1m;
        }

        var isOre = string.Equals(from, "öre/kWh", StringComparison.OrdinalIgnoreCase);
        var isKronor = string.Equals(to, "SEK/kWh", StringComparison.OrdinalIgnoreCase);
        return isOre && isKronor ? 0.01m : null;
    }

    // A point has only a start, so it lasts until the next one. The last one is as long as the one before it.
    static List<PriceSlot> SlotsAfter(List<ForecastPoint> points, DateTimeOffset afterUtc)
    {
        var ordered = points.OrderBy(point => point.StartUtc).ToList();
        var slots = new List<PriceSlot>();
        var length = LoneSlot;

        for (var i = 0; i < ordered.Count; i++)
        {
            var point = ordered[i];
            if (i + 1 < ordered.Count)
            {
                var toNext = ordered[i + 1].StartUtc - point.StartUtc;
                length = toNext < LongestSlot ? toNext : LongestSlot;
            }

            if (point.StartUtc >= afterUtc)
            {
                slots.Add(new PriceSlot(point.StartUtc, point.StartUtc + length, point.Price));
            }
        }

        return slots;
    }
}
