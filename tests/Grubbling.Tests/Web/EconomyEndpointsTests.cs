using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Web;

// The Economy tab's data over HTTP. The period is 1 to 400 days, and 30 when none is sent.
public sealed class EconomyEndpointsTests
{
    [Theory]
    [InlineData("0")]
    [InlineData("401")]
    public async Task GetEconomy_Returns400_OutsideOneToFourHundredDays(string days)
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]");
        using var client = factory.CreateClient();

        var response = await client.GetAsync($"/api/economy?days={days}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task GetEconomy_DefaultsTo30Days_AndSaysWhatIsUnknown()
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]");
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/economy");
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(30, body.GetProperty("days").GetInt32());
        Assert.Equal(0, body.GetProperty("ai").GetProperty("total").GetProperty("calls").GetInt32());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("goals").GetProperty("saved").ValueKind);
        Assert.Equal(JsonValueKind.Null, body.GetProperty("net").ValueKind);
    }

    [Fact]
    public async Task GetEconomy_HasAnAdjustmentsObject()
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]");
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/economy");
        var adjustments = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("adjustments");

        Assert.Equal(JsonValueKind.Object, adjustments.ValueKind);
        Assert.Equal(JsonValueKind.Array, adjustments.GetProperty("perAdjustment").ValueKind);
        Assert.Equal(JsonValueKind.Array, adjustments.GetProperty("withoutSensor").ValueKind);
    }
}
