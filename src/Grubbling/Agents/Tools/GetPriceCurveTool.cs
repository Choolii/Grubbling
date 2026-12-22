using System.Globalization;
using System.Text.Json;
using Grubbling.Planner;
using Grubbling.Prices;
using Grubbling.Reviews;

namespace Grubbling.Agents;

// Published prices and forecasts stay separate because their units and price components can differ.
public sealed class GetPriceCurveTool(PriceSource prices, PriceForecasts forecasts, TimeProvider timeProvider) : IAgentTool
{
    public string Name => "get_price_curve";
    public string Description => "Read published electricity price intervals and the forecast for a local date range. Forecasts are estimates and may use different units.";
    public string Level => AgentToolLevels.Read;
    public JsonElement Parameters { get; } = AgentSchema.Parse("""
        { "type": "object", "properties": {
          "start_date": { "type": "string", "description": "First local date, yyyy-MM-dd. Defaults to today." },
          "end_date": { "type": "string", "description": "Last local date, yyyy-MM-dd. Defaults to tomorrow." },
          "granularity": { "type": "string", "enum": ["native", "hour"], "description": "Native intervals or hourly averages. Defaults to native." }
        } }
        """);

    public async Task<string> RunAsync(JsonElement arguments, AgentToolContext context, CancellationToken ct)
    {
        var today = ReviewClock.LocalDay(timeProvider.GetUtcNow(), context.Zone);
        var startText = AgentArguments.Text(arguments, "start_date");
        var endText = AgentArguments.Text(arguments, "end_date");
        var start = today;
        var end = startText is null ? today.AddDays(1) : today;
        if ((startText is not null && !DateOnly.TryParseExact(startText, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out start)) ||
            (endText is not null && !DateOnly.TryParseExact(endText, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out end)))
        {
            return AgentAnswer.Error("Dates must use yyyy-MM-dd.");
        }
        if (endText is null && startText is not null) end = start;
        if (end < start || end.DayNumber - start.DayNumber > 30)
        {
            return AgentAnswer.Error("The date range must be ordered and no longer than 31 days.");
        }
        var granularity = AgentArguments.Text(arguments, "granularity") ?? "native";
        if (granularity is not ("native" or "hour")) return AgentAnswer.Error("granularity must be native or hour.");

        var list = await prices.ReadAsync(ct);
        var forecast = await forecasts.ReadAsync(context.Zone, ct);
        var slots = (list?.Slots ?? []).Where(slot => InRange(slot.StartUtc, context.Zone, start, end)).OrderBy(slot => slot.StartUtc).ToList();
        var points = (forecast?.Points ?? []).Where(point => InRange(point.StartUtc, context.Zone, start, end)).OrderBy(point => point.StartUtc).ToList();
        var published = granularity == "hour" ? Hourly(slots) : slots;
        var estimates = granularity == "hour"
            ? points.GroupBy(point => Hour(point.StartUtc)).Select(group => new ForecastPoint(group.Key, group.Average(p => p.Price), group.Average(p => p.Low), group.Average(p => p.High))).ToList()
            : points;
        return AgentAnswer.Json(new
        {
            homeTimeZone = context.Zone.Id,
            startDate = start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            endDate = end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            granularity,
            published = new { unit = list?.Unit, status = list is null ? "not_configured" : list.ReadFailed ? "unavailable" : slots.Count == 0 ? "no_data" : "available", slots = published.Select(slot => new { start = TimeZoneInfo.ConvertTime(slot.StartUtc, context.Zone), end = TimeZoneInfo.ConvertTime(slot.EndUtc, context.Zone), price = slot.Price }) },
            forecast = new { status = forecast is null ? "unavailable" : points.Count == 0 ? "no_data" : "available", source = forecast?.Source.Name, area = forecast?.Source.Zone, unit = forecast?.Source.Unit, points = estimates.Select(point => new { start = TimeZoneInfo.ConvertTime(point.StartUtc, context.Zone), price = point.Price, low = point.Low, high = point.High }) }
        });
    }

    static bool InRange(DateTimeOffset time, TimeZoneInfo zone, DateOnly start, DateOnly end)
    {
        var day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time, zone).DateTime);
        return day >= start && day <= end;
    }

    static DateTimeOffset Hour(DateTimeOffset time) => new(time.UtcDateTime.Year, time.UtcDateTime.Month, time.UtcDateTime.Day, time.UtcDateTime.Hour, 0, 0, TimeSpan.Zero);

    static List<PriceSlot> Hourly(List<PriceSlot> slots)
    {
        var portions = new List<PriceSlot>();
        foreach (var slot in slots)
        {
            for (var start = slot.StartUtc; start < slot.EndUtc;)
            {
                var end = Hour(start).AddHours(1);
                if (end > slot.EndUtc) end = slot.EndUtc;
                portions.Add(new PriceSlot(start, end, slot.Price));
                start = end;
            }
        }
        return portions.GroupBy(slot => Hour(slot.StartUtc)).OrderBy(group => group.Key)
            .Select(group => new PriceSlot(group.Min(slot => slot.StartUtc), group.Max(slot => slot.EndUtc),
                group.Sum(slot => slot.Price * (decimal)(slot.EndUtc - slot.StartUtc).TotalSeconds) / group.Sum(slot => (decimal)(slot.EndUtc - slot.StartUtc).TotalSeconds)))
            .ToList();
    }
}
