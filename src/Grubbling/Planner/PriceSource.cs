using Grubbling.HomeModel;
using Grubbling.Prices;

namespace Grubbling.Planner;

// Reads the prices of the home's price sensor with the saved recipe, or the default recipe for a home that has none.
// Null when no sensor is set. A sensor that is set but missing from Home Assistant gives an empty list, which means the
// same as prices that are not out yet. The user's VAT and fees are added here, so everything that reads prices, such as
// the planner, the chart and the AI, sees what the home pays. No AI call happens here: the recipe was proved when it was saved.
public sealed class PriceSource(HomeStore store, PriceFeed feed, HomeClock clock, TimeProvider timeProvider)
{
    public async Task<PriceList?> ReadAsync(CancellationToken ct = default)
    {
        var home = await store.LoadAsync(ct);
        var sensorId = home.PriceSensorEntityId;
        if (string.IsNullOrWhiteSpace(sensorId))
        {
            return null;
        }

        var recipe = home.PriceRecipe ?? PriceRecipe.Default();

        // Without a known zone the times cannot be read, so there are no prices yet. The zone is never guessed.
        var zone = await clock.TryZoneAsync(ct);
        if (zone is null)
        {
            return new PriceList([], recipe.Unit);
        }

        var today = PriceTime.DateOf(timeProvider.GetUtcNow(), zone);
        var inputs = await feed.ReadAsync(recipe, sensorId, today, ct);
        var prices = PriceRecipeReader.Read(recipe, inputs, zone, today);
        return prices with { Slots = PriceFees.Add(prices.Slots, home.Energy, zone) };
    }
}
