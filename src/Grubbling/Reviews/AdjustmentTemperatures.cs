using Microsoft.Extensions.Logging;
using Grubbling.HomeAssistant;
using Grubbling.Prices;
using Grubbling.Rules;

namespace Grubbling.Reviews;

// Reads the device's own temperature through a day, for the lessons. Only an adjustment whose device reports its own
// temperature is read, such as a water tank. A read that fails gives no hours and a warning, and never stops the review.
// Transient: it holds the typed HTTP client.
public sealed class AdjustmentTemperatures(HomeAssistantClient homeAssistant, ILogger<AdjustmentTemperatures> logger)
{
    // A slow Home Assistant must not hold up the review for long. This is the most all the reads together may take. A device
    // that is not read by then gets no hours.
    static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(20);

    // The hours of each such adjustment, by instruction id. Read once per review, for the local day the review is about.
    public async Task<Dictionary<string, Dictionary<string, HourTemperature>>> ReadAsync(
        List<Instruction> instructions,
        DateOnly day,
        TimeZoneInfo zone,
        CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(ReadTimeout);

        var readings = new Dictionary<string, Dictionary<string, HourTemperature>>();
        foreach (var instruction in instructions)
        {
            var entityId = instruction.Adjustment?.EntityId;
            if (entityId is null || !DeviceReadings.KeepsOwnTemperature(entityId.Split('.')[0]))
            {
                continue;
            }

            readings[instruction.Id] = await ReadDayAsync(entityId, day, zone, timeout.Token, ct);
        }

        return readings;
    }

    // slowToken ends the wait on a slow Home Assistant. ct is the caller's own token: only that one is let through.
    async Task<Dictionary<string, HourTemperature>> ReadDayAsync(
        string entityId,
        DateOnly day,
        TimeZoneInfo zone,
        CancellationToken slowToken,
        CancellationToken ct)
    {
        try
        {
            var fromUtc = LocalMidnight(day, zone);
            var toUtc = LocalMidnight(day.AddDays(1), zone);
            var history = await homeAssistant.GetHistoryAsync(entityId, fromUtc, toUtc, slowToken, withAttributes: true);
            return TemperatureHours.Of(history, day, zone);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not read the temperature of {EntityId} for {Day}, so the lessons see none of that day.", entityId, day);
            return [];
        }
    }

    static DateTimeOffset LocalMidnight(DateOnly day, TimeZoneInfo zone)
    {
        return PriceTime.LocalToUtc(zone, day.ToDateTime(TimeOnly.MinValue))
            ?? throw new InvalidOperationException($"Midnight of {day:yyyy-MM-dd} does not exist in the home's zone.");
    }
}
