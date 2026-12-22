using Grubbling.HomeAssistant;
using Grubbling.HomeModel;

namespace Grubbling.Inventory;

// Groups the home's kept entities by Home Assistant device, and counts the noise. Pure: the caller passes in what Home
// Assistant and the store said, so the rules can be tested without a home.
public static class InventoryGroups
{
    public static InventoryFacts Build(
        List<EntityState> states,
        Dictionary<string, EntityRegistryLine> registry,
        HomeData home,
        TimeZoneInfo zone,
        DateTimeOffset nowUtc)
    {
        var kept = states.Where(state => NoiseRules.KindOf(state) is null).ToList();

        var outages = OutageFinder.Find(kept, registry, nowUtc, zone);
        var inOutage = InOutage(outages);

        var groups = kept
            .GroupBy(state => DeviceKey(state.EntityId, registry))
            .Select(group => MakeGroup(group.ToList(), registry, home, inOutage, zone, nowUtc))
            .OrderBy(group => group.Area is null ? 1 : 0)
            .ThenBy(group => group.Area, StringComparer.OrdinalIgnoreCase)
            .ThenBy(group => group.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new InventoryFacts(states.Count, CountNoise(states), groups, home.Notes, outages);
    }

    // Each entity in an outage, with the time that outage began.
    static Dictionary<string, string> InOutage(List<Outage> outages)
    {
        var since = new Dictionary<string, string>();
        foreach (var outage in outages)
        {
            foreach (var entityId in outage.EntityIds)
            {
                since[entityId] = outage.Since;
            }
        }

        return since;
    }

    static List<NoiseCount> CountNoise(List<EntityState> states)
    {
        return states
            .Select(NoiseRules.KindOf)
            .Where(kind => kind is not null)
            .GroupBy(kind => kind!)
            .Select(group => new NoiseCount(group.Key, group.Count()))
            .OrderByDescending(item => item.Count)
            .ThenBy(item => item.Kind, StringComparer.Ordinal)
            .ToList();
    }

    // The entities of one Home Assistant device share a key. An entity without a device is a group of its own.
    static string DeviceKey(string entityId, Dictionary<string, EntityRegistryLine> registry)
    {
        if (registry.TryGetValue(entityId, out var line) && line.DeviceId is not null)
        {
            return line.DeviceId;
        }

        return entityId;
    }

    static FactGroup MakeGroup(
        List<EntityState> states,
        Dictionary<string, EntityRegistryLine> registry,
        HomeData home,
        Dictionary<string, string> inOutage,
        TimeZoneInfo zone,
        DateTimeOffset nowUtc)
    {
        var ordered = states.OrderBy(state => state.EntityId, StringComparer.Ordinal).ToList();
        var lines = ordered.Select(state => RegistryOf(state.EntityId, registry)).ToList();

        // The name the user gave the device in Home Assistant wins. Without a device, the entity's own name is used.
        var title = FirstText(lines.Select(line => line?.DeviceName)) ?? HomeOverview.ResolveName(ordered[0]);

        return new FactGroup(
            Title: title,
            Area: FirstText(lines.Select(line => line?.Area)),
            Manufacturer: FirstText(lines.Select(line => line?.Manufacturer)),
            Model: FirstText(lines.Select(line => line?.Model)),
            Use: null,
            Entities: ordered.Select(state => MakeEntity(state, home, inOutage, zone, nowUtc)).ToList());
    }

    static FactEntity MakeEntity(EntityState state, HomeData home, Dictionary<string, string> inOutage, TimeZoneInfo zone, DateTimeOffset nowUtc)
    {
        return new FactEntity(
            EntityId: state.EntityId,
            Name: HomeOverview.ResolveName(state),
            Domain: state.Domain,
            DeviceClass: HomeOverview.ReadText(state, "device_class"),
            State: state.State,
            Unit: HomeOverview.ReadText(state, "unit_of_measurement"),
            Alive: AliveOf(state, inOutage, zone, nowUtc),
            Profile: home.Devices.FirstOrDefault(device => device.EntityId == state.EntityId));
    }

    // An entity in an outage says so, so the AI does not raise it again as a single unavailable device.
    static string AliveOf(EntityState state, Dictionary<string, string> inOutage, TimeZoneInfo zone, DateTimeOffset nowUtc)
    {
        if (inOutage.TryGetValue(state.EntityId, out var since))
        {
            return $"in outage since {since}";
        }

        return EntityAlive.Describe(state, nowUtc, zone);
    }

    static EntityRegistryLine? RegistryOf(string entityId, Dictionary<string, EntityRegistryLine> registry)
    {
        return registry.TryGetValue(entityId, out var line) ? line : null;
    }

    static string? FirstText(IEnumerable<string?> values)
    {
        return values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
    }
}
