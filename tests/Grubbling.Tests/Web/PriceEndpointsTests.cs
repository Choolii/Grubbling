using System.Net.Http.Json;
using System.Text.Json;
using Grubbling.Tests.Fakes;
using Xunit;
using static Grubbling.Tests.Fakes.PlannerRig;

namespace Grubbling.Tests.Web;

public sealed class PriceEndpointsTests
{
    [Fact]
    public async Task GetPrices_IsEmpty_WhenNoSensorIsSet()
    {
        await using var rig = new PlannerRig();
        using var client = rig.App.CreateClient();

        var body = await client.GetFromJsonAsync<JsonElement>("/api/prices");

        Assert.Equal(JsonValueKind.Null, body.GetProperty("unit").ValueKind);
        Assert.Empty(body.GetProperty("slots").EnumerateArray());
    }

    [Fact]
    public async Task GetPrices_ListsTodayAndTomorrow_WithTheUnit()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(Day(0.90m, (19, 0.10m)), Day(1.20m));
        using var client = rig.App.CreateClient();

        var body = await client.GetFromJsonAsync<JsonElement>("/api/prices");
        var slots = body.GetProperty("slots").EnumerateArray().ToList();

        Assert.Equal("SEK/kWh", body.GetProperty("unit").GetString());
        Assert.Equal(48, slots.Count);
        Assert.Equal(FridayStartUtc, slots[0].GetProperty("startUtc").GetDateTimeOffset());
        Assert.Equal(0.10m, slots[19].GetProperty("price").GetDecimal());
    }
}
