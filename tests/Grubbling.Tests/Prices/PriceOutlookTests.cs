using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Grubbling.HomeModel;
using Grubbling.Prices;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Prices;

// The forecast behind the Home chart, with a fake Home Assistant and a fake forecast. Friday has published prices in
// SEK/kWh, and the forecast is in öre/kWh.
public sealed class PriceOutlookTests
{
    const string ForecastPath = "/api/v1/forecast/SE3";

    const string Url = "/api/prices/forecast";

    [Fact]
    public async Task OnlyPointsAfterThePublishedPrices_AreAnswered_InThePriceUnit_WithFees()
    {
        await using var rig = await RigAsync();
        await rig.Get<HomeStore>().SetEnergyAsync(new EnergySettings { FeePerKwh = 0.5m });
        using var client = rig.App.CreateClient();

        var answer = await client.GetFromJsonAsync<JsonElement>(Url);

        Assert.Equal("SEK/kWh", answer.GetProperty("unit").GetString());
        var slots = answer.GetProperty("slots").EnumerateArray().ToList();
        Assert.Equal(2, slots.Count);
        Assert.Equal(PlannerRig.SaturdayStartUtc, slots[0].GetProperty("startUtc").GetDateTimeOffset());
        Assert.Equal(PlannerRig.SaturdayStartUtc.AddHours(1), slots[0].GetProperty("endUtc").GetDateTimeOffset());
        Assert.Equal(2.3m, slots[0].GetProperty("price").GetDecimal());
        Assert.Equal(PlannerRig.SaturdayStartUtc.AddHours(2), slots[1].GetProperty("endUtc").GetDateTimeOffset());
    }

    [Fact]
    public async Task WithoutASavedForecast_NothingIsAnswered_AndNoneIsSetUp()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(PlannerRig.Day(0.9m), null);
        // This sensor names its price area, so the day plan would set the forecast up. Looking must not.
        rig.Routes["/api/states/sensor.nordpool_kwh_se3"] = rig.Routes["/api/states/" + PlannerRig.Sensor];
        await rig.Get<HomeStore>().SetPriceSensorAsync("sensor.nordpool_kwh_se3");

        var answer = await rig.Get<PriceOutlook>().ReadAsync();

        Assert.Empty(answer.Slots);
        Assert.NotEmpty((await rig.Get<Grubbling.Planner.PriceSource>().ReadAsync())!.Slots);
        Assert.Null((await rig.Get<HomeStore>().LoadAsync()).PriceForecast);
        Assert.Empty(rig.App.ForecastHandler.Calls);
    }

    [Fact]
    public async Task WithoutPublishedPrices_NothingIsAnswered()
    {
        await using var rig = await RigAsync();
        await rig.UsePricesAsync(null, null);

        var answer = await rig.Get<PriceOutlook>().ReadAsync();

        Assert.Equal("SEK/kWh", answer.Unit);
        Assert.Empty(answer.Slots);
    }

    [Fact]
    public async Task WithoutAPriceSensor_TheAnswerIsEmpty_NotAnError()
    {
        await using var rig = new PlannerRig();
        using var client = rig.App.CreateClient();

        var response = await client.GetAsync(Url);
        var answer = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(JsonValueKind.Null, answer.GetProperty("unit").ValueKind);
        Assert.Equal(0, answer.GetProperty("slots").GetArrayLength());
    }

    // There is no exchange rate to use, so numbers in another currency are not drawn on the price axis.
    [Fact]
    public async Task AForecastInAUnitThatCannotBeConverted_IsLeftOut()
    {
        await using var rig = await RigAsync();
        var source = PriceForecastSource.SpotNord("SE3");
        source.Unit = "EUR/kWh";
        await rig.Get<HomeStore>().SetPriceForecastAsync(source);

        var answer = await rig.Get<PriceOutlook>().ReadAsync();

        Assert.Empty(answer.Slots);
    }

    static async Task<PlannerRig> RigAsync()
    {
        var rig = new PlannerRig();
        await rig.UsePricesAsync(PlannerRig.Day(0.9m), null);
        await rig.Get<HomeStore>().SetPriceForecastAsync(PriceForecastSource.SpotNord("SE3"));
        rig.App.ForecastRoutes[ForecastPath] = new FakeRoute(HttpStatusCode.OK, ForecastJson());
        return rig;
    }

    // The last hour of Friday, which is already published, and the first two hours of Saturday.
    static string ForecastJson()
    {
        return """
            {"points":[
              {"start":"2026-11-06T23:00:00+01:00","priceOre":100},
              {"start":"2026-11-07T00:00:00+01:00","priceOre":180},
              {"start":"2026-11-07T01:00:00+01:00","priceOre":200}
            ]}
            """;
    }
}
