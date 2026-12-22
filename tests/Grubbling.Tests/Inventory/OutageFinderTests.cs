using System.Text.Json;
using Grubbling.HomeAssistant;
using Grubbling.Inventory;
using Xunit;

namespace Grubbling.Tests.Inventory;

// Many entities going unavailable together is one outage, found by code. The AI does not guess it.
public sealed class OutageFinderTests
{
    static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");

    // 11:00 in Stockholm on 12 Nov.
    static readonly DateTimeOffset Now = new(2026, 11, 12, 10, 0, 0, TimeSpan.Zero);

    // 05:11 in Stockholm.
    static readonly DateTimeOffset Morning = new(2026, 11, 12, 4, 11, 0, TimeSpan.Zero);

    [Fact]
    public void Find_MakesOneOutage_WithTheWindowTheTotalAndTheIntegrationsBySize()
    {
        var states = Down("tapo", 12, Morning).Concat(Down("tuya", 8, Morning.AddMinutes(1))).ToList();
        var registry = RegistryOf(states, "tapo", "tuya");

        var outage = Assert.Single(OutageFinder.Find(states, registry, Now, Zone));

        Assert.Equal(20, outage.Total);
        Assert.Equal(Morning, outage.StartUtc);
        Assert.Equal(Morning.AddMinutes(1), outage.EndUtc);
        Assert.Equal([("tapo", 12), ("tuya", 8)], outage.Integrations.Select(item => (item.Integration, item.Count)));
        Assert.Equal("05:11 today", outage.Since);
        Assert.StartsWith("20 entities went unavailable at 05:11–05:12 today and have not come back: tapo 12, tuya 8.", outage.Text);
        Assert.Contains("did not start after a restart", outage.Text);
        Assert.Contains("Settings → Devices & services", outage.Text);
    }

    [Fact]
    public void Find_MakesTwoOutages_WhenTheyAreFarApart()
    {
        var states = Down("tapo", 20, Morning).Concat(Down("zha", 25, Morning.AddHours(-30))).ToList();
        var registry = RegistryOf(states, "tapo", "zha");

        var outages = OutageFinder.Find(states, registry, Now, Zone);

        // The earlier outage comes first.
        Assert.Contains("on 10 Nov", outages[0].Text);
        Assert.Equal([25, 20], outages.Select(outage => outage.Total));
        Assert.Contains("today", outages[1].Text);
    }

    [Fact]
    public void Find_KeepsChangesWithinTenMinutesTogether_AndSplitsAfterTheGap()
    {
        var states = new List<EntityState>();
        states.AddRange(Down("a", 10, Morning));
        states.AddRange(Down("b", 10, Morning.AddMinutes(9)));
        states.AddRange(Down("c", 10, Morning.AddMinutes(30)));

        var outages = OutageFinder.Find(states, [], Now, Zone);

        Assert.Equal(20, Assert.Single(outages).Total);
    }

    [Fact]
    public void Find_FindsNothing_UnderTwentyEntities_AndIgnoresEntitiesThatAreUp()
    {
        var states = Down("tapo", 19, Morning);
        states.AddRange(Up(30));

        Assert.Empty(OutageFinder.Find(states, [], Now, Zone));
    }

    [Fact]
    public void Find_CountsEntitiesWithNoDeviceOrIntegrationAsOther()
    {
        var states = Down("tapo", 10, Morning).Concat(Down("loose", 12, Morning)).ToList();
        var registry = RegistryOf(states.Take(10).ToList(), "tapo");

        var outage = Assert.Single(OutageFinder.Find(states, registry, Now, Zone));

        Assert.Equal([("other", 12), ("tapo", 10)], outage.Integrations.Select(item => (item.Integration, item.Count)));
    }

    [Fact]
    public void Find_NamesFiveIntegrations_AndCountsTheRest()
    {
        var states = new List<EntityState>();
        var registry = new Dictionary<string, EntityRegistryLine>();
        for (var number = 0; number < 8; number++)
        {
            var name = $"int{number}";
            var more = Down(name, 10 - number, Morning);
            states.AddRange(more);
            foreach (var entity in RegistryOf(more, name))
            {
                registry[entity.Key] = entity.Value;
            }
        }

        var outage = Assert.Single(OutageFinder.Find(states, registry, Now, Zone));

        Assert.Equal(8, outage.Integrations.Count);
        Assert.Contains("int0 10, int1 9, int2 8, int3 7, int4 6, and 3 more.", outage.Text);
    }

    [Fact]
    public void Find_TreatsUnknownLikeUnavailable_AndNamesTheDateForAnOlderOutage()
    {
        var states = Down("tapo", 20, Morning.AddDays(-3), "unknown");

        var outage = Assert.Single(OutageFinder.Find(states, [], Now, Zone));

        Assert.Equal("05:11 on 9 Nov", outage.Since);
    }

    [Fact]
    public void WithoutOutageConcerns_DropsAConcernWhoseEntitiesAreAllInAnOutage()
    {
        var states = Down("tapo", 20, Morning);
        var outage = Assert.Single(OutageFinder.Find(states, [], Now, Zone));
        var concerns = new List<EntityText>
        {
            new(["sensor.tapo_0", "sensor.tapo_1"], "Both are unavailable."),
            new(["sensor.tapo_0", "sensor.other"], "One is in an outage, one is not."),
            new([], "A concern about no device.")
        };

        var kept = OutageFinder.WithoutOutageConcerns(concerns, [outage]);

        Assert.Equal(["One is in an outage, one is not.", "A concern about no device."], kept.Select(concern => concern.Text));
    }

    static List<EntityState> Down(string prefix, int count, DateTimeOffset changed, string state = "unavailable")
    {
        return Enumerable.Range(0, count)
            .Select(number => State($"sensor.{prefix}_{number}", state, changed))
            .ToList();
    }

    static List<EntityState> Up(int count)
    {
        return Enumerable.Range(0, count)
            .Select(number => State($"sensor.up_{number}", "on", Morning))
            .ToList();
    }

    // Each integration owns the entities whose id starts with its name. The others have a device but no integration.
    static Dictionary<string, EntityRegistryLine> RegistryOf(List<EntityState> states, params string[] integrations)
    {
        var registry = new Dictionary<string, EntityRegistryLine>();
        foreach (var state in states)
        {
            var integration = integrations.FirstOrDefault(name => state.EntityId.StartsWith($"sensor.{name}_"));
            registry[state.EntityId] = new EntityRegistryLine { EntityId = state.EntityId, DeviceId = "dev", Integration = integration };
        }

        return registry;
    }

    static EntityState State(string entityId, string state, DateTimeOffset changed)
    {
        return new EntityState
        {
            EntityId = entityId,
            State = state,
            Attributes = new Dictionary<string, JsonElement>(),
            LastChanged = changed,
            LastUpdated = changed
        };
    }
}
