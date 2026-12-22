using System.Text.Json;

namespace Grubbling.Prices;

// One slot of a forecast. Low and High are the likely range. They equal Price when the service gives no range.
public sealed record ForecastPoint(DateTimeOffset StartUtc, decimal Price, decimal Low, decimal High);

// Turns a forecast answer into points, by the field names its source names. Pure. A point that cannot be read is skipped,
// because one odd slot is no reason to drop the whole forecast.
public static class PriceForecastReader
{
    public static List<ForecastPoint> Read(string json, PriceForecastSource source, TimeZoneInfo zone)
    {
        using var document = JsonDocument.Parse(json);

        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            return [];
        }

        if (!root.TryGetProperty(source.PointsField, out var list) || list.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var points = new List<ForecastPoint>();
        foreach (var item in list.EnumerateArray())
        {
            var point = PointOf(item, source, zone);
            if (point is not null)
            {
                points.Add(point);
            }
        }

        return points;
    }

    static ForecastPoint? PointOf(JsonElement item, PriceForecastSource source, TimeZoneInfo zone)
    {
        if (item.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var start = TextOf(item, source.StartField);
        var startUtc = start is null ? null : PriceTime.Parse(start, zone);
        var price = NumberOf(item, source.PriceField);
        if (startUtc is null || price is null)
        {
            return null;
        }

        var low = NumberOf(item, source.LowField) ?? price.Value;
        var high = NumberOf(item, source.HighField) ?? price.Value;
        return new ForecastPoint(startUtc.Value, price.Value, low, high);
    }

    static string? TextOf(JsonElement item, string field)
    {
        if (!item.TryGetProperty(field, out var value) || value.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        return value.GetString();
    }

    static decimal? NumberOf(JsonElement item, string? field)
    {
        if (field is null || !item.TryGetProperty(field, out var value))
        {
            return null;
        }

        if (value.ValueKind != JsonValueKind.Number || !value.TryGetDecimal(out var number))
        {
            return null;
        }

        return number;
    }
}
