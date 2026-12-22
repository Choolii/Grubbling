using System.Globalization;
using System.Text.Json;

namespace Grubbling.Solar;

// Reads Home Assistant's answer to energy/solar_forecast. Each forecast the Energy dashboard uses has "wh_hours": a time
// and the Wh made from then on. The home can have several, such as one per roof, so they are added up hour by hour. Pure.
public static class SolarForecastReader
{
    const decimal WhPerKwh = 1000;

    public static List<SolarHour> Read(JsonElement forecasts)
    {
        var hours = new SortedDictionary<DateTimeOffset, decimal>();
        if (forecasts.ValueKind != JsonValueKind.Object)
        {
            return [];
        }

        foreach (var forecast in forecasts.EnumerateObject())
        {
            if (forecast.Value.ValueKind == JsonValueKind.Object && forecast.Value.TryGetProperty("wh_hours", out var points))
            {
                AddPoints(points, hours);
            }
        }

        return hours.Select(hour => new SolarHour(hour.Key, hour.Value / WhPerKwh)).ToList();
    }

    // A forecast with half hours has two points in the same hour. A point that cannot be read is skipped.
    static void AddPoints(JsonElement points, SortedDictionary<DateTimeOffset, decimal> hours)
    {
        if (points.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        foreach (var point in points.EnumerateObject())
        {
            var isTime = DateTimeOffset.TryParse(point.Name, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time);
            if (!isTime || point.Value.ValueKind != JsonValueKind.Number || !point.Value.TryGetDecimal(out var wh))
            {
                continue;
            }

            var utc = time.ToUniversalTime();
            var hour = new DateTimeOffset(utc.Year, utc.Month, utc.Day, utc.Hour, 0, 0, TimeSpan.Zero);
            hours[hour] = hours.GetValueOrDefault(hour) + wh;
        }
    }
}
