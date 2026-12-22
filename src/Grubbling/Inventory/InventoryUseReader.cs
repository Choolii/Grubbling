using Grubbling.HomeAssistant;

namespace Grubbling.Inventory;

// Reads a week of history for the devices that can be used, and adds a use line to each. The calls are made one at a time,
// so a small computer is not flooded. A device whose history cannot be read gets no use line, and the run goes on.
public sealed class InventoryUseReader(HomeAssistantClient homeAssistant, ILogger<InventoryUseReader> logger)
{
    // The most devices one run reads history for. A big home keeps the rest without a use line.
    public const int MaxDevices = 40;

    public static readonly TimeSpan Window = TimeSpan.FromDays(7);

    // The kinds of device the planner switches, in the order they are read first.
    static readonly string[] UseDomains = ["switch", "light", "fan", "climate", "water_heater"];

    public async Task<List<FactGroup>> AddUseAsync(List<FactGroup> groups, DateTimeOffset nowUtc, TimeZoneInfo zone, CancellationToken ct)
    {
        var result = groups.ToList();

        foreach (var pick in ChooseDevices(groups))
        {
            var use = await ReadUseAsync(pick, nowUtc, zone, ct);
            if (use is not null)
            {
                result[pick.Index] = result[pick.Index] with { Use = use.Line };
            }
        }

        return result;
    }

    // The devices to read: the ones with a power sensor first, then by domain order. At most MaxDevices.
    public static List<UsePick> ChooseDevices(List<FactGroup> groups)
    {
        var picks = new List<UsePick>();
        for (var index = 0; index < groups.Count; index++)
        {
            var group = groups[index];
            var main = group.Entities
                .Where(entity => UseDomains.Contains(entity.Domain))
                .OrderBy(entity => Array.IndexOf(UseDomains, entity.Domain))
                .FirstOrDefault();

            if (main is null)
            {
                continue;
            }

            var power = group.Entities.FirstOrDefault(IsPowerSensor);
            picks.Add(new UsePick(index, main, power, Array.IndexOf(UseDomains, main.Domain)));
        }

        return picks
            .OrderBy(pick => pick.Power is null ? 1 : 0)
            .ThenBy(pick => pick.DomainRank)
            .Take(MaxDevices)
            .ToList();
    }

    static bool IsPowerSensor(FactEntity entity)
    {
        return entity.Domain == "sensor"
            && entity.DeviceClass == "power"
            && (entity.Unit == "W" || entity.Unit == "kW");
    }

    async Task<DeviceUse?> ReadUseAsync(UsePick pick, DateTimeOffset nowUtc, TimeZoneInfo zone, CancellationToken ct)
    {
        var fromUtc = nowUtc - Window;
        try
        {
            var history = await homeAssistant.GetHistoryAsync(pick.Main.EntityId, fromUtc, nowUtc, ct);
            var power = pick.Power is null
                ? new List<EntityState>()
                : await homeAssistant.GetHistoryAsync(pick.Power.EntityId, fromUtc, nowUtc, ct);

            return UseSummary.Summarize(history, power, pick.Power?.Unit, fromUtc, nowUtc, zone);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Could not read the history of {EntityId}, so it has no use line in the inventory.", pick.Main.EntityId);
            return null;
        }
    }
}

// One device to read. Index is its place in the groups, and DomainRank is its place in the domain order.
public sealed record UsePick(int Index, FactEntity Main, FactEntity? Power, int DomainRank);
