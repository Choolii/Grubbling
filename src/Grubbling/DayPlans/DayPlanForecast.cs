using System.Globalization;
using Grubbling.Prices;

namespace Grubbling.DayPlans;

// The price forecast as the AI reads it. It is a guess, so it is kept coarse: one line per day after the published prices,
// next to the forecast's own average for today. The forecast's unit may not be the price sensor's (öre without VAT
// against SEK with VAT, say), so the AI compares a forecast day only with "todayAverage", never with "prices". Pure.
public static class DayPlanForecast
{
    // Null when there is no forecast, or when it has nothing for today to compare with, or no day after the published ones.
    public static ForecastInput? Of(PriceForecast forecast, TimeZoneInfo zone, DateOnly today, DateOnly lastPublishedDay)
    {
        var source = forecast.Source;
        var byDay = forecast.Points
            .GroupBy(point => PriceTime.DateOf(point.StartUtc, zone))
            .ToDictionary(group => group.Key, group => group.ToList());

        if (!byDay.TryGetValue(today, out var todayPoints))
        {
            return null;
        }

        var days = new List<ForecastDay>();
        foreach (var date in byDay.Keys.Where(date => date > lastPublishedDay).Order())
        {
            days.Add(OneDay(date, byDay[date], zone));
        }

        if (days.Count == 0)
        {
            return null;
        }

        return new ForecastInput(source.Name, source.Unit, Round(todayPoints.Average(point => point.Price)), days);
    }

    static ForecastDay OneDay(DateOnly date, List<ForecastPoint> points, TimeZoneInfo zone)
    {
        var hours = HourlyAverages(points, zone);
        var cheapest = hours.MinBy(hour => hour.Value).Key;
        var dearest = hours.MaxBy(hour => hour.Value).Key;

        return new ForecastDay(
            Date: date,
            Average: Round(points.Average(point => point.Price)),
            Low: Round(points.Average(point => point.Low)),
            High: Round(points.Average(point => point.High)),
            CheapestHour: cheapest,
            DearestHour: dearest);
    }

    // Each hour's average, keyed "HH" in local time, so the cheapest and dearest hour are whole hours.
    static Dictionary<string, decimal> HourlyAverages(List<ForecastPoint> points, TimeZoneInfo zone)
    {
        var hours = new Dictionary<string, decimal>();
        foreach (var hour in points.GroupBy(point => TimeZoneInfo.ConvertTime(point.StartUtc, zone).Hour))
        {
            var key = hour.Key.ToString("00", CultureInfo.InvariantCulture);
            hours[key] = hour.Average(point => point.Price);
        }

        return hours;
    }

    // Three decimals, as for the prices, so a forecast in kr/kWh keeps its detail too.
    static decimal Round(decimal value)
    {
        return Math.Round(value, 3, MidpointRounding.AwayFromZero);
    }
}
