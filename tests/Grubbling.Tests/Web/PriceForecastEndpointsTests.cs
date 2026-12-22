using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Grubbling.HomeModel;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Web;

// The Settings choice of price area for the forecast. It is off until the user picks an area, because it is read online.
public sealed class PriceForecastEndpointsTests
{
    [Fact]
    public async Task TheForecast_IsOffByDefault_AndRoundTripsThroughTheApi()
    {
        await using var rig = new PlannerRig();
        using var client = rig.App.CreateClient();

        var before = await client.GetFromJsonAsync<JsonElement>("/api/home");
        var turnedOn = await client.PutAsJsonAsync("/api/prices/forecast", new { zone = "SE3" });
        var on = await client.GetFromJsonAsync<JsonElement>("/api/home");
        await client.PutAsJsonAsync("/api/prices/forecast", new { zone = "" });
        var off = await client.GetFromJsonAsync<JsonElement>("/api/home");

        Assert.Equal(JsonValueKind.Null, before.GetProperty("priceForecastZone").ValueKind);
        Assert.Contains("SE3", before.GetProperty("priceForecastZones").EnumerateArray().Select(zone => zone.GetString()));
        Assert.Equal(HttpStatusCode.OK, turnedOn.StatusCode);
        Assert.Equal("SE3", on.GetProperty("priceForecastZone").GetString());
        Assert.Equal("SpotNord", on.GetProperty("priceForecastName").GetString());
        Assert.Equal(JsonValueKind.Null, off.GetProperty("priceForecastZone").ValueKind);
    }

    [Fact]
    public async Task AnUnknownArea_IsRefused_AndNothingIsSaved()
    {
        await using var rig = new PlannerRig();
        using var client = rig.App.CreateClient();

        var answer = await client.PutAsJsonAsync("/api/prices/forecast", new { zone = "../admin" });
        var home = await rig.Get<HomeStore>().LoadAsync();

        Assert.Equal(HttpStatusCode.BadRequest, answer.StatusCode);
        Assert.Null(home.PriceForecast);
    }
}
