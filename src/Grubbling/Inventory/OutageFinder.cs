using System.Globalization;
using Grubbling.HomeAssistant;

namespace Grubbling.Inventory;

// Finds the outages among the kept entities. Pure: the caller passes in the states and the registry.
public static class OutageFinder
{
    // Fewer entities than this going down together is a few broken devices, not an outage.
    public const int MinEntities = 20;

    // Changes closer together than this belong to one outage. A restart brings the integrations up over a few minutes.
    public static readonly TimeSpan MaxGap = TimeSpan.FromMinutes(10);

    // The integrations named in the text. The rest are counted as "and N more".
    const int NamedIntegrations = 5;

    const string NoIntegration = "other";

    public static List<Outage> Find(
        List<EntityState> kept,
        Dictionary<string, EntityRegistryLine> registry,
        DateTimeOffset nowUtc,
        TimeZoneInfo zone)
    {
        var down = kept
            .Where(state => state.State is "unavailable" or "unknown")
            .OrderBy(state => state.LastChanged)
            .ToList();

        return Clusters(down)
            .Where(cluster => cluster.Count >= MinEntities)
            .Select(cluster => MakeOutage(cluster, registry, nowUtc, zone))
            .ToList();
    }

    // The entities of one outage are the ones that went down within MaxGap of the one before. The list is sorted by time.
    static List<List<EntityState>> Clusters(List<EntityState> down)
    {
        var clusters = new List<List<EntityState>>();

        foreach (var state in down)
        {
            var current = clusters.Count > 0 ? clusters[^1] : null;
            if (current is not null && state.LastChanged - current[^1].LastChanged <= MaxGap)
            {
                current.Add(state);
                continue;
            }

            clusters.Add([state]);
        }

        return clusters;
    }

    static Outage MakeOutage(List<EntityState> cluster, Dictionary<string, EntityRegistryLine> registry, DateTimeOffset nowUtc, TimeZoneInfo zone)
    {
        var start = cluster[0].LastChanged;
        var end = cluster[^1].LastChanged;
        var integrations = Count(cluster, registry);

        return new Outage(
            StartUtc: start,
            EndUtc: end,
            Total: cluster.Count,
            Integrations: integrations,
            EntityIds: cluster.Select(state => state.EntityId).ToList(),
            Since: $"{Clock(start, zone)} {DayWord(start, nowUtc, zone)}",
            Text: Describe(cluster.Count, integrations, start, end, nowUtc, zone));
    }

    // Biggest first. Entities with no device, or a device with no integration, count as "other".
    static List<IntegrationCount> Count(List<EntityState> cluster, Dictionary<string, EntityRegistryLine> registry)
    {
        return cluster
            .GroupBy(state => IntegrationOf(state.EntityId, registry))
            .Select(group => new IntegrationCount(group.Key, group.Count()))
            .OrderByDescending(item => item.Count)
            .ThenBy(item => item.Integration, StringComparer.Ordinal)
            .ToList();
    }

    static string IntegrationOf(string entityId, Dictionary<string, EntityRegistryLine> registry)
    {
        if (registry.TryGetValue(entityId, out var line) && !string.IsNullOrWhiteSpace(line.Integration))
        {
            return line.Integration;
        }

        return NoIntegration;
    }

    static string Describe(int total, List<IntegrationCount> integrations, DateTimeOffset start, DateTimeOffset end, DateTimeOffset nowUtc, TimeZoneInfo zone)
    {
        var named = integrations.Take(NamedIntegrations).Select(item => $"{item.Integration} {item.Count}").ToList();
        var left = integrations.Count - NamedIntegrations;
        var list = left > 0 ? $"{string.Join(", ", named)}, and {left} more" : string.Join(", ", named);

        return $"{total} entities went unavailable at {Window(start, end, zone)} {DayWord(start, nowUtc, zone)} and have not come back: {list}. "
            + "This usually means these integrations did not start after a restart. "
            + "Check them under Settings → Devices & services in Home Assistant.";
    }

    // "05:11–05:12", or "05:11" when both are in the same minute.
    static string Window(DateTimeOffset start, DateTimeOffset end, TimeZoneInfo zone)
    {
        var from = Clock(start, zone);
        var to = Clock(end, zone);
        return from == to ? from : $"{from}–{to}";
    }

    static string Clock(DateTimeOffset time, TimeZoneInfo zone)
    {
        return TimeZoneInfo.ConvertTime(time, zone).ToString("HH:mm", CultureInfo.InvariantCulture);
    }

    // "today", "yesterday", or "on 9 Nov", all in the home's zone.
    static string DayWord(DateTimeOffset time, DateTimeOffset nowUtc, TimeZoneInfo zone)
    {
        var day = TimeZoneInfo.ConvertTime(time, zone).Date;
        var today = TimeZoneInfo.ConvertTime(nowUtc, zone).Date;

        if (day == today)
        {
            return "today";
        }

        if (day == today.AddDays(-1))
        {
            return "yesterday";
        }

        return "on " + day.ToString("d MMM", CultureInfo.InvariantCulture);
    }

    // Concerns the AI raised only about devices that are in an outage are dropped: the outage already tells the user. A
    // concern that names no device is kept.
    public static List<EntityText> WithoutOutageConcerns(List<EntityText> concerns, List<Outage> outages)
    {
        var inOutage = outages.SelectMany(outage => outage.EntityIds).ToHashSet();

        return concerns
            .Where(concern => concern.EntityIds.Count == 0 || !concern.EntityIds.All(inOutage.Contains))
            .ToList();
    }
}
