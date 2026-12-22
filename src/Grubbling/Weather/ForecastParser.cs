using System.Globalization;
using System.Text.Json;

namespace Grubbling.Weather;

// Reads the hourly forecast out of the answer of weather.get_forecasts. Pure, so the shape can be tested without Home Assistant.
public static class ForecastParser
{
    // The answer is { "weather.home": { "forecast": [ ... ] } }. Newer Home Assistant wraps it in service_response,
    // and older versions answer with the object at the top, so both are read.
    public static List<ForecastHour> Parse(JsonElement answer, string entityId)
    {
        var root = ServiceResponseOf(answer);
        if (!TryGetProperty(root, entityId, out var entity))
        {
            return [];
        }

        if (!TryGetProperty(entity, "forecast", out var forecast) || forecast.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var hours = new List<ForecastHour>();
        foreach (var item in forecast.EnumerateArray())
        {
            var hour = ReadHour(item);
            if (hour is not null)
            {
                hours.Add(hour);
            }
        }

        return hours.OrderBy(hour => hour.TimeUtc).ToList();
    }

    static JsonElement ServiceResponseOf(JsonElement answer)
    {
        return TryGetProperty(answer, "service_response", out var wrapped) ? wrapped : answer;
    }

    // An item without a readable time or temperature is skipped. The rest of the forecast is still useful.
    static ForecastHour? ReadHour(JsonElement item)
    {
        if (!TryGetProperty(item, "datetime", out var time) || time.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        if (!TryGetProperty(item, "temperature", out var temperature) || temperature.ValueKind != JsonValueKind.Number)
        {
            return null;
        }

        if (!DateTimeOffset.TryParse(time.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var start))
        {
            return null;
        }

        return new ForecastHour(start.ToUniversalTime(), temperature.GetDecimal());
    }

    // Only an object has properties. Reading one from another kind of value would throw, so it is checked first.
    static bool TryGetProperty(JsonElement element, string name, out JsonElement value)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            return element.TryGetProperty(name, out value);
        }

        value = default;
        return false;
    }
}
