using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Grubbling.Executor;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.HomeModel;

public sealed class HomeOverviewBuildTests
{
    const string StatesJson = """
        [
          { "entity_id": "switch.floor_heat", "state": "on", "attributes": { "friendly_name": "Floor heating" }, "last_changed": "2026-11-06T06:30:00+00:00" },
          { "entity_id": "lock.garage", "state": "locked", "attributes": { "friendly_name": "Garage lock" }, "last_changed": "2026-11-06T06:30:00+00:00" },
          { "entity_id": "sensor.aaa_forecast", "state": "sunny", "attributes": { "friendly_name": "Forecast", "forecast": [] }, "last_changed": "2026-11-06T06:30:00+00:00" },
          { "entity_id": "sensor.nordpool_kwh_se3", "state": "1.23", "attributes": { "unit_of_measurement": "SEK/kWh", "raw_today": [] }, "last_changed": "2026-11-06T06:30:00+00:00" },
          { "entity_id": "sun.sun", "state": "above_horizon", "attributes": {}, "last_changed": "2026-11-06T06:30:00+00:00" }
        ]
        """;

    // Only the switch has an area. The lock and the price sensor are not in any room.
    const string AreasJson = """["switch.floor_heat","Bathroom"]""";

    [Fact]
    public async Task BuildAsync_GroupsByRoom_MarksProtectedAndSuggestsPriceSensor()
    {
        using var folder = new TempDirectory();
        var overview = CreateOverview(folder.Folder);

        var snapshot = await overview.BuildAsync();

        var room = Assert.Single(snapshot.Rooms);
        Assert.Equal("Bathroom", room.Name);
        Assert.Equal("switch.floor_heat", Assert.Single(room.Devices).EntityId);
        Assert.Equal(2, snapshot.Unassigned.Count);
        var garageLock = snapshot.Unassigned.Single(device => device.EntityId == "lock.garage");
        Assert.Equal("Garage lock", garageLock.Name);
        Assert.True(garageLock.IsProtected);
        Assert.Equal("sensor.nordpool_kwh_se3", snapshot.SuggestedPriceSensorEntityId);
    }

    [Fact]
    public async Task BuildAsync_KeepsDevices_WhenAreaLookupFails()
    {
        // Areas are optional. A failed template call must not hide the devices.
        using var folder = new TempDirectory();
        var failing = new FakeRoute(HttpStatusCode.InternalServerError, "template error");
        var overview = CreateOverview(folder.Folder, failing);

        var snapshot = await overview.BuildAsync();

        Assert.Empty(snapshot.Rooms);
        Assert.Equal(3, snapshot.Unassigned.Count);
    }

    [Fact]
    public async Task BuildAsync_DoesNotSuggestPriceSensor_WhenOneIsSaved()
    {
        using var folder = new TempDirectory();
        var store = new HomeStore(TestSettings.For(folder.Folder));
        await store.SetPriceSensorAsync("sensor.nordpool_kwh_se3");
        var overview = CreateOverview(folder.Folder);

        var snapshot = await overview.BuildAsync();

        Assert.Equal("sensor.nordpool_kwh_se3", snapshot.PriceSensorEntityId);
        Assert.Null(snapshot.SuggestedPriceSensorEntityId);
    }

    [Fact]
    public async Task BuildAsync_ProfileRoomBeatsHomeAssistantArea()
    {
        using var folder = new TempDirectory();
        var store = new HomeStore(TestSettings.For(folder.Folder));
        await store.SaveProfileAsync(new DeviceProfile { EntityId = "switch.floor_heat", Room = "Utility" });
        var overview = CreateOverview(folder.Folder);

        var snapshot = await overview.BuildAsync();

        Assert.Equal("Utility", Assert.Single(snapshot.Rooms).Name);
    }

    [Fact]
    public async Task BuildAsync_ReadsClimateTemperatures_AndSensorDeviceClass()
    {
        // An adjustment needs the target, the current temperature and the range of a heat pump, and the device class of
        // a sensor, to tell an indoor thermometer from a power meter.
        const string states = """
            [
              { "entity_id": "climate.luftvarmepump", "state": "heat", "attributes": { "friendly_name": "Luftvärmepump", "temperature": 21, "current_temperature": 21.5, "min_temp": 16, "max_temp": 30 }, "last_changed": "2026-11-06T06:30:00+00:00" },
              { "entity_id": "sensor.vardagsrum", "state": "21.5", "attributes": { "friendly_name": "Vardagsrum", "device_class": "temperature", "unit_of_measurement": "°C" }, "last_changed": "2026-11-06T06:30:00+00:00" }
            ]
            """;
        using var folder = new TempDirectory();
        var overview = CreateOverview(folder.Folder, statesJson: states);

        var snapshot = await overview.BuildAsync();

        var heatPump = snapshot.Unassigned.Single(device => device.EntityId == "climate.luftvarmepump");
        Assert.Equal(21m, heatPump.TargetTemperature);
        Assert.Equal(21.5m, heatPump.CurrentTemperature);
        Assert.Equal(16m, heatPump.MinTemperature);
        Assert.Equal(30m, heatPump.MaxTemperature);
        var sensor = snapshot.Unassigned.Single(device => device.EntityId == "sensor.vardagsrum");
        Assert.Equal("temperature", sensor.DeviceClass);
    }

    static HomeOverview CreateOverview(string dataDirectory, FakeRoute? areasRoute = null, string? statesJson = null)
    {
        var settings = TestSettings.For(dataDirectory);
        var routes = new Dictionary<string, FakeRoute>
        {
            ["/api/template"] = areasRoute ?? new FakeRoute(HttpStatusCode.OK, AreasJson)
        };

        var handler = new FakeHttpHandler(HttpStatusCode.OK, statesJson ?? StatesJson, routes);
        var client = new HomeAssistantClient(new HttpClient(handler), settings);
        return new HomeOverview(client, new HomeStore(settings), NullLogger<HomeOverview>.Instance);
    }

    [Fact]
    public async Task BuildAsync_ListsPriceSensorsFirst_SoAForecastListsDoNotCrowdTheChoice()
    {
        // The forecast sensor sorts first by name, but it has no price unit, so the Nord Pool sensor comes first.
        using var folder = new TempDirectory();
        var overview = CreateOverview(folder.Folder);

        var snapshot = await overview.BuildAsync();

        Assert.Equal(["sensor.nordpool_kwh_se3", "sensor.aaa_forecast"], snapshot.PriceSensorCandidates);
        Assert.Equal("sensor.nordpool_kwh_se3", snapshot.SuggestedPriceSensorEntityId);
    }
}
