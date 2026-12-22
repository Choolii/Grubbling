using Microsoft.Extensions.Logging;
using Grubbling.Checks;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;
using Grubbling.Rules;
using Grubbling.Settings;

namespace Grubbling.DayPlans;

// Reads the prices and the guard history of one lowering and writes its check. Writing a check never stops the device from
// being put back: the caller writes it after the put-back, and any failure here is logged and left at that.
// Transient: it holds the typed HTTP client, which the history call needs.
public sealed class AdjustmentCheckWriter(
    AdjustmentCheckStore store,
    PriceHistory prices,
    DeviceLookup devices,
    HomeAssistantClient homeAssistant,
    GrubblingSettings settings,
    ILogger<AdjustmentCheckWriter> logger)
{
    // A slow Home Assistant must not hold up the planner pass for long. This is the most all the guard readings together may
    // take. A sensor that is not read by then is left out.
    static readonly TimeSpan HistoryTimeout = TimeSpan.FromSeconds(20);

    // Only a lowering that really changed the device has a check. A skipped step or a failed call has no setting to put back.
    public async Task WriteAsync(
        AdjustmentRecord record,
        string how,
        DateTimeOffset endedUtc,
        Adjustment? adjustment,
        AdjustmentPass pass,
        CancellationToken ct)
    {
        if (record.AppliedValue is null || record.ReturnValue is null)
        {
            return;
        }

        try
        {
            var kept = await prices.ListAsync(pass.Unit, ct);
            // The reading starts when the device was really lowered, which may be later than planned.
            var lowest = await LowestGuardAsync(adjustment?.GuardSensorIds ?? [], record.AppliedUtc ?? record.StepStartUtc, endedUtc, ct);
            var facts = new AdjustmentCheckFacts(record, how, endedUtc, kept, pass.Unit, pass.Zone, lowest, settings.DryRun);
            await store.AddAsync(AdjustmentCheckMaker.Make(facts), ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not write the check of the lowering of {EntityId}. The device was put back as planned.", record.EntityId);
        }
    }

    // The coldest reading of any guard sensor. A sensor whose history cannot be read is left out, so the check may
    // have no reading for it. Null when no sensor has one.
    async Task<LowestGuardReading?> LowestGuardAsync(List<string> sensorIds, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(HistoryTimeout);

        LowestGuardReading? lowest = null;
        foreach (var sensorId in sensorIds)
        {
            var reading = await LowestOfAsync(sensorId, fromUtc, toUtc, timeout.Token, ct);
            if (reading is not null && (lowest is null || reading.Value < lowest.Value))
            {
                lowest = reading;
            }
        }

        return lowest;
    }

    // slowToken ends the wait on a slow Home Assistant. ct is the caller's own token: only that one is let through.
    async Task<LowestGuardReading?> LowestOfAsync(
        string sensorId,
        DateTimeOffset fromUtc,
        DateTimeOffset toUtc,
        CancellationToken slowToken,
        CancellationToken ct)
    {
        try
        {
            // A water tank's temperature is in its attributes, so only such a device asks for them.
            var withAttributes = DeviceReadings.KeepsOwnTemperature(sensorId.Split('.')[0]);
            var history = await homeAssistant.GetHistoryAsync(sensorId, fromUtc, toUtc, slowToken, withAttributes: withAttributes);
            var lowest = LowestNumber(history);
            if (lowest is null)
            {
                return null;
            }

            return new LowestGuardReading(await NameOfAsync(sensorId, slowToken), lowest.Value);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not read the history of guard sensor {EntityId}, so the check leaves it out.", sensorId);
            return null;
        }
    }

    // A state with no number, such as unavailable, is not a reading, so it is skipped.
    static decimal? LowestNumber(List<EntityState> history)
    {
        decimal? lowest = null;
        foreach (var state in history)
        {
            if (DeviceReadings.NumberOf(state) is not { } value)
            {
                continue;
            }

            if (lowest is null || value < lowest.Value)
            {
                lowest = value;
            }
        }

        return lowest;
    }

    // The friendly name when Home Assistant knows the sensor. Otherwise its entity id, so the check still names it.
    async Task<string> NameOfAsync(string sensorId, CancellationToken ct)
    {
        var state = await devices.FindStateAsync(sensorId, ct);
        return state is null ? sensorId : HomeOverview.ResolveName(state);
    }
}
