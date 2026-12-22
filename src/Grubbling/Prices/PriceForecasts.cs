using System.Text.Json;
using Grubbling.HomeModel;

namespace Grubbling.Prices;

// A forecast that was read, with the source it came from.
public sealed record PriceForecast(PriceForecastSource Source, List<ForecastPoint> Points);

// The price forecast for the coming days. When no source was chosen but the configured price sensor names a known
// Nordic bidding area, SpotNord is set up automatically for that same area. Null when no area can be known or it
// cannot be read. A missing forecast never stops the day plan: it is only a hint about the days after the published prices.
// Transient: it holds the typed HTTP client.
public sealed class PriceForecasts(
    HomeStore store,
    PriceForecastClient client,
    PriceForecastCache cache,
    TimeProvider timeProvider,
    ILogger<PriceForecasts> logger)
{
    public async Task<PriceForecast?> ReadAsync(TimeZoneInfo zone, CancellationToken ct)
    {
        var home = await store.LoadAsync(ct);
        var source = home.PriceForecast;
        if (source is null)
        {
            var inferred = PriceForecastSource.InferSpotNordFromSensor(home.PriceSensorEntityId);
            if (inferred is null)
            {
                return null;
            }

            // This is atomic with a Settings save: a user selection made at the same time wins.
            source = await store.SetPriceForecastIfMissingAsync(inferred, ct);
            if (source is null)
            {
                return null;
            }

            logger.LogInformation("Set up SpotNord price forecast automatically for {Zone}, inferred from price sensor {SensorId}", source.Zone, home.PriceSensorEntityId);
        }

        var points = await PointsAsync(source, zone, ct);
        if (points is null)
        {
            return null;
        }

        // The same fees as on the published prices, so the coming days can be compared with today.
        return new PriceForecast(source, PriceFees.Add(points, home.Energy, zone));
    }

    // The saved source's points without fees, for a reader that only shows them. Unlike ReadAsync it never sets a source up,
    // because looking at a page must not start reading a service the home does not read yet.
    public async Task<PriceForecast?> ReadSavedAsync(TimeZoneInfo zone, CancellationToken ct)
    {
        var home = await store.LoadAsync(ct);
        var source = home.PriceForecast;
        if (source is null)
        {
            return null;
        }

        var points = await PointsAsync(source, zone, ct);
        return points is null ? null : new PriceForecast(source, points);
    }

    async Task<List<ForecastPoint>?> PointsAsync(PriceForecastSource source, TimeZoneInfo zone, CancellationToken ct)
    {
        // Only a plain https address is read, so a hand-edited home file cannot point the request at the local network
        // over plain http.
        var address = source.AddressForZone();
        if (!PriceForecastSource.IsValidZone(source.Zone) || !IsHttps(address))
        {
            logger.LogWarning("The price forecast is set up wrong: zone '{Zone}', address '{Address}'", source.Zone, source.Address);
            return null;
        }

        var nowUtc = timeProvider.GetUtcNow();
        var cached = cache.Get(address, nowUtc);
        if (cached.Fresh)
        {
            return cached.Points;
        }

        var points = await TryReadAsync(source, address, zone, ct);
        cache.Put(address, nowUtc, points);
        return points;
    }

    static bool IsHttps(string address)
    {
        return Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;
    }

    // A failure is logged in one plain line. The cache keeps it for fifteen minutes, so the log does not fill up.
    async Task<List<ForecastPoint>?> TryReadAsync(PriceForecastSource source, string address, TimeZoneInfo zone, CancellationToken ct)
    {
        try
        {
            var json = await client.ReadAsync(address, ct);
            var points = PriceForecastReader.Read(json, source, zone);
            if (points.Count == 0)
            {
                logger.LogWarning("The price forecast from {Name} had no prices Grubbling could read", source.Name);
                return null;
            }

            return points;
        }
        catch (PriceForecastFailedException ex)
        {
            logger.LogWarning("Could not read the price forecast from {Name}: {Message}", source.Name, ex.Message);
            return null;
        }
        catch (JsonException ex)
        {
            logger.LogWarning("The price forecast from {Name} was not valid JSON: {Message}", source.Name, ex.Message);
            return null;
        }
    }
}
