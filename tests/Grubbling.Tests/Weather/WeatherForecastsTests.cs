using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Grubbling.Tests.Fakes;
using Grubbling.Weather;
using Xunit;

namespace Grubbling.Tests.Weather;

// The real app with a fake Home Assistant. The weather entities are listed by /api/states, and the forecast is
// asked for at /api/services/weather/get_forecasts (the query string is not part of the route key).
public sealed class WeatherForecastsTests
{
    const string StatesRoute = "/api/states";
    const string ForecastRoute = "/api/services/weather/get_forecasts";
    const string ForecastCall = "POST /api/services/weather/get_forecasts";

    static readonly string States = """
        [
          { "entity_id": "sensor.outside", "state": "1.2" },
          { "entity_id": "weather.aaa", "state": "cloudy" },
          { "entity_id": "weather.home", "state": "snowy" }
        ]
        """;

    static readonly string Forecast = """
        { "changed_states": [], "service_response": { "weather.home": { "forecast": [
          { "datetime": "2026-12-03T15:00:00+00:00", "condition": "cloudy", "temperature": 1.2 },
          { "datetime": "2026-12-03T16:00:00+00:00", "condition": "snowy", "temperature": 0.4 }
        ] } } }
        """;

    [Fact]
    public async Task ReadAsync_PrefersWeatherHome()
    {
        var time = new ManualTimeProvider(PlannerRig.NowUtc);
        await using var app = Factory(new Dictionary<string, FakeRoute>
        {
            [StatesRoute] = new FakeRoute(HttpStatusCode.OK, States),
            [ForecastRoute] = new FakeRoute(HttpStatusCode.OK, Forecast)
        }, time);

        var forecast = await Weather(app).ReadAsync(CancellationToken.None);

        Assert.NotNull(forecast);
        Assert.Equal("weather.home", forecast.EntityId);
        Assert.Equal(2, forecast.Hours.Count);
        Assert.Equal(1.2m, forecast.Hours[0].Temperature);
    }

    [Fact]
    public async Task ReadAsync_AsksForHourlyForecastOfTheChosenEntity()
    {
        var time = new ManualTimeProvider(PlannerRig.NowUtc);
        await using var app = Factory(new Dictionary<string, FakeRoute>
        {
            [StatesRoute] = new FakeRoute(HttpStatusCode.OK, States),
            [ForecastRoute] = new FakeRoute(HttpStatusCode.OK, Forecast)
        }, time);

        await Weather(app).ReadAsync(CancellationToken.None);

        var body = app.HomeHandler.Bodies[app.HomeHandler.Calls.IndexOf(ForecastCall)];
        Assert.Contains("\"entity_id\":\"weather.home\"", body);
        Assert.Contains("\"type\":\"hourly\"", body);
    }

    [Fact]
    public async Task ReadAsync_ReturnsNull_WhenThereIsNoWeatherEntity()
    {
        var time = new ManualTimeProvider(PlannerRig.NowUtc);
        await using var app = Factory(new Dictionary<string, FakeRoute>
        {
            [StatesRoute] = new FakeRoute(HttpStatusCode.OK, """[{ "entity_id": "sensor.outside", "state": "1.2" }]""")
        }, time);

        var forecast = await Weather(app).ReadAsync(CancellationToken.None);

        Assert.Null(forecast);
        Assert.DoesNotContain(ForecastCall, app.HomeHandler.Calls);
    }

    [Fact]
    public async Task ReadAsync_DoesNotAskAgain_WithinThirtyMinutes()
    {
        var time = new ManualTimeProvider(PlannerRig.NowUtc);
        await using var app = Factory(new Dictionary<string, FakeRoute>
        {
            [StatesRoute] = new FakeRoute(HttpStatusCode.OK, States),
            [ForecastRoute] = new FakeRoute(HttpStatusCode.OK, Forecast)
        }, time);
        var weather = Weather(app);

        await weather.ReadAsync(CancellationToken.None);
        time.Now = time.Now.AddMinutes(29);
        var second = await weather.ReadAsync(CancellationToken.None);

        Assert.NotNull(second);
        Assert.Equal(1, app.HomeHandler.Calls.Count(call => call == ForecastCall));
    }

    [Fact]
    public async Task ReadAsync_ReturnsNull_WhenHomeAssistantFails()
    {
        var time = new ManualTimeProvider(PlannerRig.NowUtc);
        await using var app = Factory(new Dictionary<string, FakeRoute>
        {
            [StatesRoute] = new FakeRoute(HttpStatusCode.OK, States),
            [ForecastRoute] = new FakeRoute(HttpStatusCode.InternalServerError, "boom")
        }, time);

        var forecast = await Weather(app).ReadAsync(CancellationToken.None);

        Assert.Null(forecast);
    }

    GrubblingAppFactory Factory(Dictionary<string, FakeRoute> routes, ManualTimeProvider time)
    {
        return new GrubblingAppFactory(HttpStatusCode.OK, "[]", routes) { Time = time };
    }

    static WeatherForecasts Weather(GrubblingAppFactory app)
    {
        return app.Services.GetRequiredService<WeatherForecasts>();
    }
}
