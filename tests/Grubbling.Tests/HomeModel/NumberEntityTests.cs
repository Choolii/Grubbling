using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.HomeModel;

public sealed class NumberEntityTests
{
    // A heat pump's temperature offset. Its state is the setting, and min and max give the range.
    const string OffsetStates = """
        [
          { "entity_id": "number.heat_pump_temperature_control", "state": "0", "attributes": { "friendly_name": "Temperature Control", "min": -10, "max": 10, "step": 1, "unit_of_measurement": "°C" }, "last_changed": "2026-11-06T06:30:00+00:00" },
          { "entity_id": "number.heat_pump_fan_speed", "state": "50", "attributes": { "friendly_name": "Fan speed", "min": 0, "max": 100, "unit_of_measurement": "%" }, "last_changed": "2026-11-06T06:30:00+00:00" },
          { "entity_id": "number.config_retry_count", "state": "3", "attributes": { "friendly_name": "Retry count", "min": 0, "max": 10 }, "last_changed": "2026-11-06T06:30:00+00:00" }
        ]
        """;

    const string NoAreasJson = "[]";

    [Fact]
    public void ANumberInCelsius_IsRelevant()
    {
        var entity = EntityStates.Create("number.heat_pump_temperature_control", "0", ("unit_of_measurement", "°C"));

        Assert.True(HomeOverview.IsRelevant(entity));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("%")]
    [InlineData("°F")]
    public void ANumberNotInCelsius_IsNotRelevant(string? unit)
    {
        var attributes = unit is null
            ? Array.Empty<(string, string)>()
            : new[] { ("unit_of_measurement", unit) };
        var entity = EntityStates.Create("number.config_value", "50", attributes);

        Assert.False(HomeOverview.IsRelevant(entity));
    }

    [Fact]
    public async Task ANumberInDegrees_TakesStateAsTarget_AndMinMaxAsRange()
    {
        var snapshot = await BuildHomeAsync(OffsetStates);

        var offset = snapshot.Unassigned.Single(device => device.EntityId == "number.heat_pump_temperature_control");
        Assert.Equal(0m, offset.TargetTemperature);
        Assert.Equal(-10m, offset.MinTemperature);
        Assert.Equal(10m, offset.MaxTemperature);
        Assert.Null(offset.CurrentTemperature);
    }

    [Fact]
    public async Task ANumberInDegrees_IsDescribedWithItsSettingAndRange()
    {
        var snapshot = await BuildHomeAsync(OffsetStates);

        var text = HomeDescription.Describe(snapshot);

        Assert.Contains("- number.heat_pump_temperature_control \"Temperature Control\" (0 °C) — set to 0 °C, allowed -10–10 °C\n", text);
    }

    [Fact]
    public async Task OtherNumbers_AreLeftOutOfTheDeviceList()
    {
        var snapshot = await BuildHomeAsync(OffsetStates);

        var ids = snapshot.Unassigned.Select(device => device.EntityId).ToList();
        Assert.DoesNotContain("number.heat_pump_fan_speed", ids);
        Assert.DoesNotContain("number.config_retry_count", ids);
    }

    static async Task<HomeSnapshot> BuildHomeAsync(string statesJson)
    {
        using var folder = new TempDirectory();
        var settings = TestSettings.For(folder.Folder);
        var routes = new Dictionary<string, FakeRoute>
        {
            ["/api/template"] = new FakeRoute(HttpStatusCode.OK, NoAreasJson)
        };

        var handler = new FakeHttpHandler(HttpStatusCode.OK, statesJson, routes);
        var client = new HomeAssistantClient(new HttpClient(handler), settings);
        var overview = new HomeOverview(client, new HomeStore(settings), NullLogger<HomeOverview>.Instance);

        return await overview.BuildAsync();
    }
}
