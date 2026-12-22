using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Grubbling.HomeModel;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Web;

public sealed class HomeEndpointsTests
{
    const string StatesJson = """
        [
          { "entity_id": "switch.floor_heat", "state": "on", "attributes": { "friendly_name": "Floor heating" }, "last_changed": "2026-11-06T06:30:00+00:00" },
          { "entity_id": "lock.garage", "state": "locked", "attributes": { "friendly_name": "Garage lock" }, "last_changed": "2026-11-06T06:30:00+00:00" }
        ]
        """;

    const string FloorHeatStateJson = """{"entity_id":"switch.floor_heat","state":"on","attributes":{},"last_changed":"2026-11-06T06:30:00+00:00"}""";

    const string PriceStateJson = """{"entity_id":"sensor.nordpool_kwh_se3","state":"1.23","attributes":{"raw_today":[]},"last_changed":"2026-11-06T06:30:00+00:00"}""";

    const string NotFoundJson = """{"message":"Entity not found."}""";

    [Fact]
    public async Task GetHome_ReturnsRoomFromHomeAssistantArea()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var body = await client.GetFromJsonAsync<JsonElement>("/api/home");

        var room = Assert.Single(body.GetProperty("rooms").EnumerateArray());
        Assert.Equal("Bathroom", room.GetProperty("name").GetString());
        var unassigned = Assert.Single(body.GetProperty("unassigned").EnumerateArray());
        Assert.Equal("lock.garage", unassigned.GetProperty("entityId").GetString());
    }

    [Fact]
    public async Task PutDevice_Returns404_ForUnknownEntity()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var profile = new DeviceProfile { EntityId = "switch.nope" };

        var response = await client.PutAsJsonAsync("/api/home/devices/switch.nope", profile);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task PutDevice_Returns400_WhenBodyNamesAnotherEntity()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var profile = new DeviceProfile { EntityId = "lock.garage" };

        var response = await client.PutAsJsonAsync("/api/home/devices/switch.floor_heat", profile);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // Null is the default: the domain decides, so a switch is not protected unless the user says so.
    [Fact]
    public async Task PutDevice_LeavesIsProtectedNull_WhenTheDefaultIsKept()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var response = await client.PutAsJsonAsync("/api/home/devices/switch.floor_heat", new { entityId = "switch.floor_heat", isProtected = (bool?)null });
        var saved = await response.Content.ReadFromJsonAsync<JsonElement>();
        var home = await client.GetFromJsonAsync<JsonElement>("/api/home");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(JsonValueKind.Null, saved.GetProperty("isProtected").ValueKind);
        Assert.False(FloorHeat(home).GetProperty("isProtected").GetBoolean());
    }

    [Fact]
    public async Task PutDevice_SavesIsProtectedTrue_AndGetHomeShowsItProtected()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var response = await client.PutAsJsonAsync("/api/home/devices/switch.floor_heat", new { entityId = "switch.floor_heat", isProtected = true });
        var saved = await response.Content.ReadFromJsonAsync<JsonElement>();
        var home = await client.GetFromJsonAsync<JsonElement>("/api/home");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(saved.GetProperty("isProtected").GetBoolean());
        Assert.True(FloorHeat(home).GetProperty("isProtected").GetBoolean());
    }

    // False is an explicit "not protected", which wins over the default.
    [Fact]
    public async Task PutDevice_SavesIsProtectedFalse_AndGetHomeShowsItNotProtected()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var response = await client.PutAsJsonAsync("/api/home/devices/switch.floor_heat", new { entityId = "switch.floor_heat", isProtected = false });
        var saved = await response.Content.ReadFromJsonAsync<JsonElement>();
        var home = await client.GetFromJsonAsync<JsonElement>("/api/home");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(saved.GetProperty("isProtected").GetBoolean());
        Assert.False(FloorHeat(home).GetProperty("isProtected").GetBoolean());
    }

    [Fact]
    public async Task PutDevice_Returns400_WhenPowerIsNotAboveZero()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var profile = new DeviceProfile { EntityId = "switch.floor_heat", PowerKw = 0m };

        var response = await client.PutAsJsonAsync("/api/home/devices/switch.floor_heat", profile);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task PutDevice_TrimsNicknames_AndDropsBlankOnes()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var body = new { entityId = "switch.floor_heat", nicknames = new[] { " hot water ", "  ", null } };

        var response = await client.PutAsJsonAsync("/api/home/devices/switch.floor_heat", body);
        var saved = await response.Content.ReadFromJsonAsync<JsonElement>();

        var nickname = Assert.Single(saved.GetProperty("nicknames").EnumerateArray());
        Assert.Equal("hot water", nickname.GetString());
    }

    [Fact]
    public async Task PutDevice_SavesRoom_AndGetHomeShowsIt()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var profile = new DeviceProfile { EntityId = "switch.floor_heat", Room = "Workshop" };

        var saved = await client.PutAsJsonAsync("/api/home/devices/switch.floor_heat", profile);
        var body = await client.GetFromJsonAsync<JsonElement>("/api/home");

        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var room = Assert.Single(body.GetProperty("rooms").EnumerateArray());
        Assert.Equal("Workshop", room.GetProperty("name").GetString());
    }

    [Fact]
    public async Task PriceSensor_Returns200_ForKnownEntity()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var response = await client.PutAsJsonAsync("/api/home/price-sensor", new { entityId = "sensor.nordpool_kwh_se3" });
        var home = await client.GetFromJsonAsync<JsonElement>("/api/home");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("sensor.nordpool_kwh_se3", home.GetProperty("priceSensorEntityId").GetString());
    }

    [Fact]
    public async Task PriceSensor_Returns404_ForUnknownEntity()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var response = await client.PutAsJsonAsync("/api/home/price-sensor", new { entityId = "sensor.nope" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task PriceSensor_Returns400_WhenEntityIdIsBlank()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var response = await client.PutAsJsonAsync("/api/home/price-sensor", new { entityId = " " });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task PostNote_ThenGetNotes_ListsIt()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var posted = await client.PostAsJsonAsync("/api/home/notes", new { text = "Floor takes 2 hours to warm", entityId = "switch.floor_heat" });
        var notes = await client.GetFromJsonAsync<JsonElement>("/api/home/notes");

        Assert.Equal(HttpStatusCode.OK, posted.StatusCode);
        var note = Assert.Single(notes.EnumerateArray());
        Assert.Equal("Floor takes 2 hours to warm", note.GetProperty("text").GetString());
    }

    [Fact]
    public async Task PostNote_Returns400_WhenTextIsBlank()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/home/notes", new { text = "   " });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task PostNote_Returns400_WhenTextIsLongerThan500Characters()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/home/notes", new { text = new string('x', 501) });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task DeleteNote_Returns404_ForUnknownId()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var response = await client.DeleteAsync("/api/home/notes/missing1");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetDescription_ReturnsPlainText()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/home/description");
        var text = await response.Content.ReadAsStringAsync();

        Assert.Equal("text/plain", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("Room: Bathroom", text);
    }

    // The floor heat is the only device in the Bathroom room of the test home.
    static JsonElement FloorHeat(JsonElement home)
    {
        var room = Assert.Single(home.GetProperty("rooms").EnumerateArray());
        return Assert.Single(room.GetProperty("devices").EnumerateArray());
    }

    static GrubblingAppFactory CreateFactory()
    {
        // Each entity lookup gets its own answer: known entities return their state, unknown ones return 404.
        var routesByPath = new Dictionary<string, FakeRoute>
        {
            ["/api/template"] = new FakeRoute(HttpStatusCode.OK, """["switch.floor_heat","Bathroom"]"""),
            ["/api/states/switch.floor_heat"] = new FakeRoute(HttpStatusCode.OK, FloorHeatStateJson),
            ["/api/states/switch.nope"] = new FakeRoute(HttpStatusCode.NotFound, NotFoundJson),
            ["/api/states/sensor.nordpool_kwh_se3"] = new FakeRoute(HttpStatusCode.OK, PriceStateJson),
            ["/api/states/sensor.nope"] = new FakeRoute(HttpStatusCode.NotFound, NotFoundJson)
        };

        return new GrubblingAppFactory(HttpStatusCode.OK, StatesJson, routesByPath);
    }
}
