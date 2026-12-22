using System.Globalization;
using System.Text.Json;
using Grubbling.Weather;

namespace Grubbling.Agents;

// The outdoor temperature for the next two days, by hour. The times are local, the same zone the agent reads the day in.
public sealed class GetWeatherForecastTool(WeatherForecasts forecasts, TimeProvider timeProvider) : IAgentTool
{
    // Two days ahead is what the planner can use. Further out, a forecast is too rough to act on.
    static readonly TimeSpan Horizon = TimeSpan.FromHours(48);

    public string Name => "get_weather_forecast";

    public string Description => "Get the hourly outdoor temperature forecast from Home Assistant's weather entity.";

    public string Level => AgentToolLevels.Read;

    public JsonElement Parameters { get; } = AgentSchema.Parse("""{ "type": "object", "properties": {} }""");

    public async Task<string> RunAsync(JsonElement arguments, AgentToolContext context, CancellationToken ct)
    {
        var forecast = await forecasts.ReadAsync(ct);
        if (forecast is null)
        {
            return AgentAnswer.Json(new { hours = Array.Empty<object>(), note = "No weather forecast. Home Assistant has no weather entity, or it did not answer." });
        }

        var nowUtc = timeProvider.GetUtcNow();
        var untilUtc = nowUtc + Horizon;

        var hours = new List<object>();
        foreach (var hour in forecast.Hours)
        {
            if (hour.TimeUtc < nowUtc || hour.TimeUtc >= untilUtc)
            {
                continue;
            }

            hours.Add(new { time = LocalTime(hour.TimeUtc, context.Zone), temperature = hour.Temperature });
        }

        return AgentAnswer.Json(new { entity = forecast.EntityId, hours });
    }

    static string LocalTime(DateTimeOffset utc, TimeZoneInfo zone)
    {
        var local = TimeZoneInfo.ConvertTime(utc, zone);
        return local.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
    }
}
