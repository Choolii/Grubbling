using Grubbling.HomeAssistant;
using Grubbling.HomeModel;

namespace Grubbling.Solar;

// The solar forecast from Home Assistant's Energy dashboard, kept in memory between the planner's passes. Whatever
// integration the user picked there works, so nothing here knows about any of them. Singleton: it holds the last answer.
public sealed class SolarForecasts(HomeAssistantEvents homeAssistant, TimeProvider timeProvider, ILogger<SolarForecasts> logger)
{
    // A new forecast makes the goals be planned again, so it is not read more often than it helps.
    static readonly TimeSpan ReadEvery = TimeSpan.FromHours(3);
    static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(15);

    // The planner waits for the answer, so a Home Assistant that hangs must not hold it for long.
    static readonly TimeSpan ReadCap = TimeSpan.FromSeconds(15);

    List<SolarHour> hours = [];
    DateTimeOffset nextReadUtc = DateTimeOffset.MinValue;

    // Null when the user does not count solar, or when there is no forecast to count.
    public async Task<SolarPlan?> PlanAsync(EnergySettings energy, CancellationToken ct)
    {
        if (!energy.UseSolar)
        {
            return null;
        }

        var forecast = await ReadAsync(ct);
        return forecast.Count == 0 ? null : new SolarPlan(forecast, energy.HomeUseKw, energy.SellPrice);
    }

    // Empty when there is no forecast. After a failed read the last one is kept, because old sun beats no sun.
    public async Task<List<SolarHour>> ReadAsync(CancellationToken ct)
    {
        var nowUtc = timeProvider.GetUtcNow();
        if (nowUtc < nextReadUtc)
        {
            return hours;
        }

        nextReadUtc = nowUtc + RetryAfter;
        using var cap = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cap.CancelAfter(ReadCap);
        try
        {
            hours = SolarForecastReader.Read(await homeAssistant.ReadSolarForecastAsync(cap.Token));
            nextReadUtc = nowUtc + ReadEvery;
            if (hours.Count == 0)
            {
                logger.LogWarning("Home Assistant's Energy dashboard has no solar forecast, so goals are planned without the sun.");
            }
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning("Could not read the solar forecast from Home Assistant: {Message}", ex.Message);
        }

        return hours;
    }
}
