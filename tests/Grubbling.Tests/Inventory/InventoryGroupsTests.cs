using Grubbling.HomeAssistant;
using Grubbling.HomeModel;
using Grubbling.Inventory;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Inventory;

// The home's entities become groups: one group per Home Assistant device, the noise counted and left out.
public sealed class InventoryGroupsTests
{
    static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");

    static readonly DateTimeOffset Now = new(2026, 11, 12, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Build_GroupsEntitiesOfOneDevice_AndKeepsAnEntityWithoutDeviceAlone()
    {
        var facts = Build();

        var floor = facts.Groups.Single(group => group.Title == "Floor heating");
        Assert.Equal(["sensor.floor_power", "switch.floor_heat"], floor.Entities.Select(entity => entity.EntityId));
        Assert.Equal("Bathroom", floor.Area);
        Assert.Equal("Acme", floor.Manufacturer);
        Assert.Equal("Heat 1", floor.Model);

        var kitchen = facts.Groups.Single(group => group.Entities.Any(entity => entity.EntityId == "light.kitchen"));
        Assert.Equal("Kitchen light", kitchen.Title);
        Assert.Single(kitchen.Entities);
    }

    [Fact]
    public void Build_CountsNoiseByKind_AndLeavesItOutOfTheGroups()
    {
        var facts = Build();

        Assert.Equal(6, facts.EntityCount);
        Assert.Equal(
            [("signal strength", 1), ("update", 1)],
            facts.Noise.Select(item => (item.Kind, item.Count)));
        Assert.DoesNotContain(facts.Groups.SelectMany(group => group.Entities), entity => entity.EntityId == "update.core");
    }

    [Fact]
    public void Build_GivesEachEntityItsAliveLineAndItsUnit()
    {
        var facts = Build();

        var outdoor = facts.Groups.Single(group => group.Area == "Garden").Entities.Single();
        Assert.Equal("unavailable since 5 Nov", outdoor.Alive);
        Assert.Equal("°C", outdoor.Unit);
        Assert.Equal("temperature", outdoor.DeviceClass);
        Assert.Equal("ok", facts.Groups.Single(group => group.Title == "Floor heating").Entities.First(entity => entity.EntityId == "switch.floor_heat").Alive);
    }

    [Fact]
    public void Build_AddsWhatTheUserAlreadySaidAboutEachEntity_AndTheNotes()
    {
        var facts = Build();

        var kitchen = facts.Groups.Single(group => group.Title == "Kitchen light").Entities.Single();
        Assert.Equal(["kitchen"], kitchen.Profile!.Nicknames);
        Assert.Equal("The floor takes two hours.", Assert.Single(facts.Notes).Text);
    }

    // An entity in an outage says so in its alive line, and the facts keep the outage for the page.
    [Fact]
    public void Build_MarksEntitiesInAnOutage_AndKeepsTheOutage()
    {
        var down = new DateTimeOffset(2026, 11, 12, 4, 11, 0, TimeSpan.Zero);
        var states = Enumerable.Range(0, 20)
            .Select(number => Entity($"switch.pump_{number}", "unavailable", $"Pump {number}", changed: down))
            .Append(Entity("light.kitchen", "off", "Kitchen light"))
            .ToList();

        var facts = InventoryGroups.Build(states, [], new HomeData(), Zone, Now);

        var outage = Assert.Single(facts.Outages);
        Assert.Equal(20, outage.Total);
        var pump = facts.Groups.Single(group => group.Title == "Pump 0").Entities.Single();
        Assert.Equal("in outage since 05:11 today", pump.Alive);
        Assert.Equal("ok", facts.Groups.Single(group => group.Title == "Kitchen light").Entities.Single().Alive);
    }

    // Groups sit by area, the ones with no area last, so the page reads the house room by room.
    [Fact]
    public void Build_OrdersGroupsByArea_WithoutAreaLast()
    {
        var facts = Build();

        Assert.Equal(["Bathroom", "Garden", "Kitchen"], facts.Groups.Select(group => group.Area));
    }

    static InventoryFacts Build()
    {
        var states = new List<EntityState>
        {
            Entity("switch.floor_heat", "on", "Floor heating"),
            Entity("sensor.floor_power", "1800", "Floor power", ("device_class", "power"), ("unit_of_measurement", "W")),
            Entity("light.kitchen", "off", "Kitchen light"),
            Entity("update.core", "off", "Core update"),
            Entity("sensor.wifi", "-60", "Wi-Fi", ("device_class", "signal_strength")),
            Entity("sensor.outdoor", "unavailable", "Outdoor", ("device_class", "temperature"), ("unit_of_measurement", "°C"))
        };

        var registry = new Dictionary<string, EntityRegistryLine>
        {
            ["switch.floor_heat"] = Line("switch.floor_heat", "Bathroom", "dev_floor", "Floor heating", "Acme", "Heat 1"),
            ["sensor.floor_power"] = Line("sensor.floor_power", null, "dev_floor", "Floor heating", "Acme", "Heat 1"),
            ["light.kitchen"] = Line("light.kitchen", "Kitchen", null, null, null, null),
            ["sensor.outdoor"] = Line("sensor.outdoor", "Garden", null, null, null, null)
        };

        var home = new HomeData
        {
            Devices = [new DeviceProfile { EntityId = "light.kitchen", Nicknames = ["kitchen"] }],
            Notes = [new MemoryNote { Id = "note1", Text = "The floor takes two hours." }]
        };

        return InventoryGroups.Build(states, registry, home, Zone, Now);
    }

    static EntityState Entity(string entityId, string state, string name, params (string Key, string Value)[] attributes)
    {
        return Entity(entityId, state, name, null, attributes);
    }

    static EntityState Entity(string entityId, string state, string name, DateTimeOffset? changed, params (string Key, string Value)[] attributes)
    {
        var values = new Dictionary<string, System.Text.Json.JsonElement>
        {
            ["friendly_name"] = System.Text.Json.JsonSerializer.SerializeToElement(name)
        };

        foreach (var (key, value) in attributes)
        {
            values[key] = System.Text.Json.JsonSerializer.SerializeToElement(value);
        }

        var lastChanged = changed ?? (state == "unavailable" ? new DateTimeOffset(2026, 11, 5, 10, 0, 0, TimeSpan.Zero) : Now);
        return new EntityState
        {
            EntityId = entityId,
            State = state,
            Attributes = values,
            LastChanged = lastChanged,
            LastUpdated = Now
        };
    }

    static EntityRegistryLine Line(string entityId, string? area, string? deviceId, string? deviceName, string? manufacturer, string? model)
    {
        return new EntityRegistryLine
        {
            EntityId = entityId,
            Area = area,
            DeviceId = deviceId,
            DeviceName = deviceName,
            Manufacturer = manufacturer,
            Model = model
        };
    }
}
