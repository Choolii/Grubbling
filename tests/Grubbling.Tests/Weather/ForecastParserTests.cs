using System.Text.Json;
using Grubbling.Weather;
using Xunit;

namespace Grubbling.Tests.Weather;

public sealed class ForecastParserTests
{
    [Fact]
    public void Parse_ReadsTheServiceResponseShape()
    {
        var answer = Json("""
            {
              "changed_states": [],
              "service_response": {
                "weather.home": {
                  "forecast": [
                    { "datetime": "2026-12-03T15:00:00+00:00", "condition": "cloudy", "temperature": 1.2 },
                    { "datetime": "2026-12-03T16:00:00+00:00", "condition": "snowy", "temperature": -0.5 }
                  ]
                }
              }
            }
            """);

        var hours = ForecastParser.Parse(answer, "weather.home");

        Assert.Equal(2, hours.Count);
        Assert.Equal(1.2m, hours[0].Temperature);
        Assert.Equal(-0.5m, hours[1].Temperature);
    }

    [Fact]
    public void Parse_ReadsTheTopLevelShape()
    {
        var answer = Json("""
            { "weather.home": { "forecast": [ { "datetime": "2026-12-03T15:00:00+00:00", "temperature": 2 } ] } }
            """);

        var hours = ForecastParser.Parse(answer, "weather.home");

        var hour = Assert.Single(hours);
        Assert.Equal(2m, hour.Temperature);
    }

    [Fact]
    public void Parse_SkipsAnItemWithoutTemperature()
    {
        var answer = Json("""
            { "weather.home": { "forecast": [
              { "datetime": "2026-12-03T15:00:00+00:00", "condition": "cloudy" },
              { "datetime": "2026-12-03T16:00:00+00:00", "temperature": 3 }
            ] } }
            """);

        var hours = ForecastParser.Parse(answer, "weather.home");

        var hour = Assert.Single(hours);
        Assert.Equal(3m, hour.Temperature);
    }

    [Fact]
    public void Parse_OrdersByTime()
    {
        var answer = Json("""
            { "weather.home": { "forecast": [
              { "datetime": "2026-12-03T17:00:00+00:00", "temperature": 3 },
              { "datetime": "2026-12-03T15:00:00+00:00", "temperature": 1 },
              { "datetime": "2026-12-03T16:00:00+00:00", "temperature": 2 }
            ] } }
            """);

        var hours = ForecastParser.Parse(answer, "weather.home");

        Assert.Equal(new[] { 1m, 2m, 3m }, hours.Select(hour => hour.Temperature));
    }

    [Fact]
    public void Parse_ConvertsTheTimeToUtc()
    {
        var answer = Json("""
            { "weather.home": { "forecast": [ { "datetime": "2026-12-03T16:00:00+01:00", "temperature": 1 } ] } }
            """);

        var hour = Assert.Single(ForecastParser.Parse(answer, "weather.home"));

        Assert.Equal(new DateTimeOffset(2026, 12, 3, 15, 0, 0, TimeSpan.Zero), hour.TimeUtc);
        Assert.Equal(TimeSpan.Zero, hour.TimeUtc.Offset);
    }

    [Fact]
    public void Parse_ReturnsNothing_WhenTheEntityIsNotInTheAnswer()
    {
        var answer = Json("""{ "weather.other": { "forecast": [] } }""");

        Assert.Empty(ForecastParser.Parse(answer, "weather.home"));
    }

    static JsonElement Json(string text)
    {
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }
}
