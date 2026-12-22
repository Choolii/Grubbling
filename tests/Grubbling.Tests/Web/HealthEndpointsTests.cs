using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Web;

public sealed class HealthEndpointsTests
{
    const string TwoEntitiesJson = """
        [
          { "entity_id": "switch.boiler", "state": "on", "attributes": {}, "last_changed": "2026-11-06T06:30:00+00:00" },
          { "entity_id": "sensor.power", "state": "1200", "attributes": {}, "last_changed": "2026-11-06T06:30:00+00:00" }
        ]
        """;

    [Fact]
    public async Task Health_ReturnsOk()
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]");
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task HealthReady_ReturnsOkWithEntityCount()
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, TwoEntitiesJson);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health/ready");
        var text = await response.Content.ReadAsStringAsync();

        Assert.True(response.IsSuccessStatusCode, text);
        var body = JsonSerializer.Deserialize<JsonElement>(text);
        Assert.Equal(2, body.GetProperty("entities").GetInt32());
    }

    [Fact]
    public async Task HealthReady_Returns503_WhenHomeAssistantRejectsTheToken()
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.Unauthorized, "{\"message\":\"401: Unauthorized\"}");
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health/ready");
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("error", body.GetProperty("status").GetString());
    }
}
