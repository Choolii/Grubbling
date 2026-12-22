using Grubbling.HomeAssistant;

namespace Grubbling.Weather;

// The hourly outdoor temperature from the Home Assistant weather entity. A missing forecast never stops the planner:
// the result is null, and the callers go on without it. Transient: it holds the Home Assistant client.
public sealed class WeatherForecasts(
    HomeAssistantClient homeAssistant,
    WeatherForecastCache cache,
    TimeProvider timeProvider,
    ILogger<WeatherForecasts> logger)
{
    // weather.home is the usual name. Any other weather entity is used when that one is missing.
    const string PreferredEntityId = "weather.home";

    public async Task<OutdoorForecast?> ReadAsync(CancellationToken ct)
    {
        var nowUtc = timeProvider.GetUtcNow();
        var cached = cache.Get(nowUtc);
        if (cached.Fresh)
        {
            return cached.Forecast;
        }

        var forecast = await TryReadAsync(ct);
        cache.Put(nowUtc, forecast);
        return forecast;
    }

    // A failure is logged once here, and the cache keeps it for ten minutes, so the log does not fill up.
    async Task<OutdoorForecast?> TryReadAsync(CancellationToken ct)
    {
        try
        {
            var entityId = await PickEntityAsync(ct);
            if (entityId is null)
            {
                logger.LogInformation("No weather entity in Home Assistant, so there is no outdoor forecast");
                return null;
            }

            return await ReadHoursAsync(entityId, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not read the weather forecast from Home Assistant");
            return null;
        }
    }

    async Task<string?> PickEntityAsync(CancellationToken ct)
    {
        var states = await homeAssistant.GetStatesAsync(ct);
        var weather = states
            .Where(state => state.Domain == "weather")
            .Select(state => state.EntityId)
            .ToList();

        if (weather.Contains(PreferredEntityId))
        {
            return PreferredEntityId;
        }

        return weather.OrderBy(id => id, StringComparer.Ordinal).FirstOrDefault();
    }

    async Task<OutdoorForecast?> ReadHoursAsync(string entityId, CancellationToken ct)
    {
        var data = new Dictionary<string, object>
        {
            ["entity_id"] = entityId,
            ["type"] = "hourly"
        };

        var answer = await homeAssistant.CallServiceForResponseAsync("weather", "get_forecasts", data, ct);
        if (answer is null)
        {
            logger.LogWarning("Home Assistant gave no weather forecast for {EntityId}", entityId);
            return null;
        }

        var hours = ForecastParser.Parse(answer.Value, entityId);
        if (hours.Count == 0)
        {
            logger.LogWarning("The weather forecast for {EntityId} had no hours Grubbling could read", entityId);
            return null;
        }

        return new OutdoorForecast(entityId, hours);
    }
}
