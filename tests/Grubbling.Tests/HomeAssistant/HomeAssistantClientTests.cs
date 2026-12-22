using System.Net;
using Grubbling.HomeAssistant;
using Grubbling.Settings;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.HomeAssistant;

public sealed class HomeAssistantClientTests
{
    const string StatesJson = """
        [
          {
            "entity_id": "water_heater.main",
            "state": "heat",
            "attributes": { "friendly_name": "Water heater", "temperature": 55 },
            "last_changed": "2026-11-06T06:30:00+00:00"
          }
        ]
        """;

    [Fact]
    public async Task GetStatesAsync_ParsesEntities()
    {
        var handler = new FakeHttpHandler(HttpStatusCode.OK, StatesJson);
        var client = CreateClient(handler);

        var states = await client.GetStatesAsync();

        var state = Assert.Single(states);
        Assert.Equal("water_heater.main", state.EntityId);
        Assert.Equal("water_heater", state.Domain);
        Assert.Equal("heat", state.State);
        Assert.Equal("Water heater", state.Attributes["friendly_name"].GetString());
        Assert.Equal(new DateTimeOffset(2026, 11, 6, 6, 30, 0, TimeSpan.Zero), state.LastChanged);
    }

    [Fact]
    public async Task GetStateAsync_CallsStatePath()
    {
        var handler = new FakeHttpHandler(HttpStatusCode.OK, "{\"entity_id\":\"water_heater.main\",\"state\":\"heat\"}");
        var client = CreateClient(handler);

        await client.GetStateAsync("water_heater.main");

        Assert.Equal("/api/states/water_heater.main", handler.Path);
    }

    [Fact]
    public async Task GetTimeZoneAsync_ReadsTimeZoneFromConfig()
    {
        var handler = new FakeHttpHandler(HttpStatusCode.OK, "{\"time_zone\":\"Europe/Stockholm\",\"version\":\"2026.11.0\"}");
        var client = CreateClient(handler);

        var zone = await client.GetTimeZoneAsync();

        Assert.Equal("/api/config", handler.Path);
        Assert.Equal("Europe/Stockholm", zone);
    }

    [Fact]
    public async Task CallServiceAsync_PostsToServicePathWithBearerToken()
    {
        var handler = new FakeHttpHandler(HttpStatusCode.OK, "[]");
        var client = CreateClient(handler);

        await client.CallServiceAsync("switch", "turn_on", new { entity_id = "switch.boiler" });

        Assert.Equal("POST", handler.Method);
        Assert.Equal("/api/services/switch/turn_on", handler.Path);
        Assert.Equal("Bearer test-token", handler.Authorization);
        Assert.Contains("\"entity_id\":\"switch.boiler\"", handler.Body);
    }

    [Fact]
    public async Task CallServiceAsync_AcceptsEmptyBody()
    {
        var handler = new FakeHttpHandler(HttpStatusCode.OK, string.Empty);
        var client = CreateClient(handler);

        await client.CallServiceAsync("switch", "turn_on");

        Assert.Equal("/api/services/switch/turn_on", handler.Path);
    }

    [Fact]
    public async Task GetStatesAsync_ThrowsWithStatusCode_WhenHomeAssistantFails()
    {
        var handler = new FakeHttpHandler(HttpStatusCode.Unauthorized, "{\"message\":\"401: Unauthorized\"}");
        var client = CreateClient(handler);

        var error = await Assert.ThrowsAsync<HttpRequestException>(() => client.GetStatesAsync());

        Assert.Equal(HttpStatusCode.Unauthorized, error.StatusCode);
        Assert.Contains("401", error.Message);
    }

    [Theory]
    [InlineData("http://supervisor/core")]
    [InlineData("http://supervisor/core/")]
    public async Task GetStatesAsync_KeepsBasePathWithOrWithoutTrailingSlash(string url)
    {
        var handler = new FakeHttpHandler(HttpStatusCode.OK, "[]");
        var client = CreateClient(handler, url: url);

        await client.GetStatesAsync();

        Assert.Equal("/core/api/states", handler.Path);
    }

    [Theory]
    [InlineData("", "test-token")]
    [InlineData("http://ha.test:8123", "")]
    public async Task GetStatesAsync_Throws_WhenUrlOrTokenIsEmpty(string url, string token)
    {
        var handler = new FakeHttpHandler(HttpStatusCode.OK, "[]");
        var client = CreateClient(handler, url: url, token: token);

        await Assert.ThrowsAsync<InvalidOperationException>(() => client.GetStatesAsync());
    }

    [Fact]
    public async Task GetEntityAreasAsync_PostsTemplateAndParsesOnePairPerLine()
    {
        // Home Assistant answers the rendered template as plain text, one pair per line.
        var body = """
            ["switch.floor_heat","Bathroom"]
            ["lock.garage","Garage"]
            """;
        var handler = new FakeHttpHandler(HttpStatusCode.OK, body);
        var client = CreateClient(handler);

        var areas = await client.GetEntityAreasAsync();

        Assert.Equal("POST", handler.Method);
        Assert.Equal("/api/template", handler.Path);
        Assert.Contains("area_name", handler.Body);
        Assert.Equal(2, areas.Count);
        Assert.Equal("Bathroom", areas["switch.floor_heat"]);
        Assert.Equal("Garage", areas["lock.garage"]);
    }

    [Fact]
    public async Task GetEntityAreasAsync_ReturnsEmptyMap_ForEmptyBody()
    {
        var handler = new FakeHttpHandler(HttpStatusCode.OK, string.Empty);
        var client = CreateClient(handler);

        var areas = await client.GetEntityAreasAsync();

        Assert.Empty(areas);
    }

    [Fact]
    public async Task GetEntityAreasAsync_Throws_ForLineThatIsNotJson()
    {
        var handler = new FakeHttpHandler(HttpStatusCode.OK, "not json");
        var client = CreateClient(handler);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => client.GetEntityAreasAsync());

        Assert.Contains("not JSON", error.Message);
        Assert.Contains("not json", error.Message);
    }

    [Fact]
    public async Task GetHistoryAsync_CallsPeriodPathWithEntityAndRange()
    {
        var handler = new FakeHttpHandler(HttpStatusCode.OK, "[]");
        var client = CreateClient(handler);

        await client.GetHistoryAsync(
            "switch.water_heater",
            new DateTimeOffset(2026, 11, 6, 10, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 11, 7, 6, 30, 0, TimeSpan.Zero));

        Assert.Equal("GET", handler.Method);
        Assert.Equal("/api/history/period/2026-11-06T10%3A00%3A00Z", handler.Path);
        Assert.Contains("filter_entity_id=switch.water_heater", handler.Query);
        Assert.Contains("end_time=2026-11-07T06%3A30%3A00Z", handler.Query);
        Assert.Contains("minimal_response", handler.Query);
        Assert.Contains("no_attributes", handler.Query);
    }

    // Home Assistant refuses a history read that names no entity, so the recorder's writes are read in batches of names.
    [Fact]
    public async Task CountRecordedChangesAsync_NamesTheEntities_InBatches()
    {
        var queries = new List<string>();
        var handler = new FakeHttpHandler(HttpStatusCode.OK, "[]")
        {
            Answer = home =>
            {
                queries.Add(Uri.UnescapeDataString(home.Query));
                return (HttpStatusCode.OK, """[[{"entity_id":"sensor.s0","state":"1"},{"state":"2"},{"state":"3"}]]""");
            }
        };
        var client = CreateClient(handler);
        var ids = Enumerable.Range(0, 120).Select(number => $"sensor.s{number}").ToList();

        var counts = await client.CountRecordedChangesAsync(ids, new DateTimeOffset(2026, 11, 6, 10, 0, 0, TimeSpan.Zero));

        Assert.Equal(3, queries.Count);
        Assert.Contains("filter_entity_id=sensor.s0,sensor.s1,", queries[0]);
        Assert.Contains("sensor.s100", queries[2]);
        Assert.DoesNotContain("sensor.s49,", queries[1]);
        Assert.Equal(2, counts["sensor.s0"]);
    }

    // A water tank's temperature is an attribute, so the reply must keep the attributes and be the full one.
    [Fact]
    public async Task GetHistoryAsync_WithAttributes_AsksForTheFullReply_AndKeepsTheAttributes()
    {
        const string json = """
            [[{"entity_id":"water_heater.tank","state":"electric","attributes":{"current_temperature":47},"last_updated":"2026-11-06T05:10:00+00:00"}]]
            """;
        var handler = new FakeHttpHandler(HttpStatusCode.OK, json);
        var client = CreateClient(handler);

        var states = await client.GetHistoryAsync(
            "water_heater.tank",
            new DateTimeOffset(2026, 11, 6, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 11, 7, 0, 0, 0, TimeSpan.Zero),
            withAttributes: true);

        Assert.DoesNotContain("minimal_response", handler.Query);
        Assert.DoesNotContain("no_attributes", handler.Query);
        Assert.Equal(47m, states.Single().Attributes["current_temperature"].GetDecimal());
    }

    [Fact]
    public async Task GetHistoryAsync_FlattensTheListsAndSetsTheEntityId()
    {
        // Minimal responses name the entity only in the first state. The others have just state and last_changed.
        var body = """
            [
              [
                { "entity_id": "switch.water_heater", "state": "off", "last_changed": "2026-11-06T06:00:00+00:00" },
                { "state": "on", "last_changed": "2026-11-06T07:00:00+00:00" }
              ],
              [
                { "state": "off", "last_changed": "2026-11-06T08:00:00+00:00" }
              ]
            ]
            """;
        var handler = new FakeHttpHandler(HttpStatusCode.OK, body);
        var client = CreateClient(handler);

        var states = await client.GetHistoryAsync("switch.water_heater", DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddDays(1));

        Assert.Equal(3, states.Count);
        Assert.All(states, state => Assert.Equal("switch.water_heater", state.EntityId));
        Assert.Equal(["off", "on", "off"], states.Select(state => state.State));
        Assert.Equal(new DateTimeOffset(2026, 11, 6, 7, 0, 0, TimeSpan.Zero), states[1].LastChanged);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("[[]]")]
    [InlineData("null")]
    [InlineData("[null]")]
    public async Task GetHistoryAsync_ReturnsEmptyList_WhenThereIsNoHistory(string body)
    {
        var handler = new FakeHttpHandler(HttpStatusCode.OK, body);
        var client = CreateClient(handler);

        var states = await client.GetHistoryAsync("switch.water_heater", DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddDays(1));

        Assert.Empty(states);
    }

    static HomeAssistantClient CreateClient(FakeHttpHandler handler, string url = "http://ha.test:8123", string token = "test-token")
    {
        var settings = new GrubblingSettings
        {
            HomeAssistantUrl = url,
            HomeAssistantToken = token
        };

        return new HomeAssistantClient(new HttpClient(handler), settings);
    }
}
