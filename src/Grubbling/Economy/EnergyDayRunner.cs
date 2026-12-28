using Grubbling.Checks;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;
using Grubbling.Prices;
using Grubbling.Rules;

namespace Grubbling.Economy;

// Writes yesterday's energy of each adjusted device that has an energy sensor, or that can be estimated (see
// AdjustmentEnergy.CanEstimate), once a day after 01:00, for the Economy tab. It only reads Home Assistant. A device whose history cannot be read is left out of that day, and it is logged.
// Transient: it holds the typed HTTP client.
public sealed class EnergyDayRunner(
    InstructionStore instructions,
    HomeStore homes,
    HomeAssistantClient homeAssistant,
    PriceHistory prices,
    EnergyDayStore store,
    TimeProvider timeProvider,
    ILogger<EnergyDayRunner> logger)
{
    // Yesterday's last readings reach Home Assistant's recorder a moment after midnight, so the day is read after this hour.
    const int StartHour = 1;

    // A slow Home Assistant must not hold up the planner pass for long.
    static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(20);

    public async Task RunDueAsync(TimeZoneInfo zone, string? unit, CancellationToken ct)
    {
        var nowUtc = timeProvider.GetUtcNow();
        var local = TimeZoneInfo.ConvertTime(nowUtc, zone);
        if (local.Hour < StartHour)
        {
            return;
        }

        var yesterday = DateOnly.FromDateTime(local.DateTime).AddDays(-1);
        if (await store.LastDayAsync(ct) >= yesterday)
        {
            return;
        }

        var dayStart = PriceTime.LocalToUtc(zone, yesterday.ToDateTime(TimeOnly.MinValue));
        var dayEnd = PriceTime.LocalToUtc(zone, yesterday.AddDays(1).ToDateTime(TimeOnly.MinValue));
        if (dayStart is null || dayEnd is null)
        {
            return;
        }

        var dayPrices = await prices.ListAsync(unit, ct);
        var rows = new List<EnergyDay>();
        foreach (var device in await MeteredAsync(ct))
        {
            var figures = await ReadAsync(device, dayStart.Value, dayEnd.Value, dayPrices, ct);
            if (figures is not null)
            {
                rows.Add(new EnergyDay(yesterday, device.InstructionId, device.EntityId, device.SensorId, figures.Kwh, figures.Cost,
                    figures.AverageCost, unit, Estimated: device.PowerKw is not null));
            }
        }

        await store.SaveDayAsync(yesterday, rows, ct);
    }

    // Each device of an active adjustment that has a figure to read, once, with the first instruction that adjusts it.
    async Task<List<Metered>> MeteredAsync(CancellationToken ct)
    {
        var profiles = (await homes.LoadAsync(ct)).Devices;
        var metered = new List<Metered>();
        var seen = new HashSet<string>();
        foreach (var instruction in await instructions.ListAsync(ct))
        {
            var entityId = instruction.Adjustment?.EntityId;
            if (instruction.Status != InstructionStatus.Active || entityId is null || !seen.Add(entityId))
            {
                continue;
            }

            var profile = profiles.FirstOrDefault(item => item.EntityId == entityId);
            if (profile?.EnergySensorId is { } sensorId)
            {
                metered.Add(new Metered(instruction.Id, entityId, sensorId, null));
            }
            else if (profile?.PowerKw is { } powerKw && AdjustmentEnergy.CanEstimate(instruction.Adjustment!))
            {
                metered.Add(new Metered(instruction.Id, entityId, entityId, powerKw));
            }
        }

        return metered;
    }

    async Task<EnergyFigures?> ReadAsync(Metered device, DateTimeOffset dayStart, DateTimeOffset dayEnd, List<Planner.PriceSlot> dayPrices, CancellationToken ct)
    {
        var sensorId = device.SensorId;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(ReadTimeout);
        try
        {
            var history = await homeAssistant.GetHistoryAsync(sensorId, dayStart, dayEnd, timeout.Token);
            if (device.PowerKw is { } powerKw)
            {
                return EnergyDayMaker.FromOnTime(history, powerKw, dayStart, dayEnd, dayPrices);
            }

            var state = await homeAssistant.GetStateAsync(sensorId, timeout.Token);
            return EnergyDayMaker.Make(history, UnitOf(state), dayStart, dayEnd, dayPrices);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException && !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Could not read the energy sensor {SensorId}, so yesterday has no figure for it.", sensorId);
            return null;
        }
    }

    // PowerKw is set only for an estimate, where SensorId is the switch itself.
    sealed record Metered(string InstructionId, string EntityId, string SensorId, decimal? PowerKw);

    static string? UnitOf(EntityState state)
    {
        return state.Attributes.TryGetValue("unit_of_measurement", out var unit) ? unit.ToString() : null;
    }
}
