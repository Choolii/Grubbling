using Grubbling.Checks;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;
using Grubbling.Prices;
using Grubbling.Rules;

namespace Grubbling.Economy;

// Writes yesterday's energy of each adjusted device that has an energy sensor, once a day after 01:00, for the Economy
// tab. It only reads Home Assistant. A device whose history cannot be read is left out of that day, and it is logged.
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
        foreach (var (instructionId, entityId, sensorId) in await MeteredAsync(ct))
        {
            var figures = await ReadAsync(sensorId, dayStart.Value, dayEnd.Value, dayPrices, ct);
            if (figures is not null)
            {
                rows.Add(new EnergyDay(yesterday, instructionId, entityId, sensorId, figures.Kwh, figures.Cost, figures.AverageCost, unit));
            }
        }

        await store.SaveDayAsync(yesterday, rows, ct);
    }

    // Each device of an active adjustment that has an energy sensor, once, with the first instruction that adjusts it.
    async Task<List<(string InstructionId, string EntityId, string SensorId)>> MeteredAsync(CancellationToken ct)
    {
        var profiles = (await homes.LoadAsync(ct)).Devices;
        var metered = new List<(string, string, string)>();
        var seen = new HashSet<string>();
        foreach (var instruction in await instructions.ListAsync(ct))
        {
            var entityId = instruction.Adjustment?.EntityId;
            if (instruction.Status != InstructionStatus.Active || entityId is null || !seen.Add(entityId))
            {
                continue;
            }

            var sensorId = profiles.FirstOrDefault(profile => profile.EntityId == entityId)?.EnergySensorId;
            if (sensorId is not null)
            {
                metered.Add((instruction.Id, entityId, sensorId));
            }
        }

        return metered;
    }

    async Task<EnergyFigures?> ReadAsync(string sensorId, DateTimeOffset dayStart, DateTimeOffset dayEnd, List<Planner.PriceSlot> dayPrices, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(ReadTimeout);
        try
        {
            var state = await homeAssistant.GetStateAsync(sensorId, timeout.Token);
            var history = await homeAssistant.GetHistoryAsync(sensorId, dayStart, dayEnd, timeout.Token);
            return EnergyDayMaker.Make(history, UnitOf(state), dayStart, dayEnd, dayPrices);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException && !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Could not read the energy sensor {SensorId}, so yesterday has no figure for it.", sensorId);
            return null;
        }
    }

    static string? UnitOf(EntityState state)
    {
        return state.Attributes.TryGetValue("unit_of_measurement", out var unit) ? unit.ToString() : null;
    }
}
