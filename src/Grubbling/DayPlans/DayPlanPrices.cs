using System.Globalization;
using Grubbling.Planner;

namespace Grubbling.DayPlans;

// The prices as the AI reads them: one object per local day, with the hourly averages. Pure.
public static class DayPlanPrices
{
    // Today and every later day that has prices. Yesterday's prices are not planned from.
    public static List<DayPrices> Days(PriceList prices, TimeZoneInfo zone, DateOnly today)
    {
        var local = prices.Slots
            .Select(slot => new LocalPrice(TimeZoneInfo.ConvertTime(slot.StartUtc, zone).DateTime, slot.Price))
            .Where(item => DateOnly.FromDateTime(item.Local) >= today)
            .ToList();

        return local
            .GroupBy(item => DateOnly.FromDateTime(item.Local))
            .OrderBy(group => group.Key)
            .Select(group => OneDay(group.Key, prices.Unit, group.ToList()))
            .ToList();
    }

    static DayPrices OneDay(DateOnly date, string? unit, List<LocalPrice> slots)
    {
        var hours = HourlyAverages(slots);
        var values = hours.Values.Order().ToList();

        return new DayPrices(date, unit, values[0], values[^1], Median(values), hours);
    }

    // Every hour with a price, in hour order. A quarter-hour price counts as one of its hour's slots.
    static Dictionary<string, decimal> HourlyAverages(List<LocalPrice> slots)
    {
        var hours = new Dictionary<string, decimal>();
        foreach (var hour in slots.GroupBy(slot => slot.Local.Hour).OrderBy(group => group.Key))
        {
            var key = hour.Key.ToString("00", CultureInfo.InvariantCulture);
            hours[key] = Round(hour.Average(slot => slot.Price));
        }

        return hours;
    }

    // The middle of the sorted values. With an even count, the two middle values are averaged.
    static decimal Median(List<decimal> sorted)
    {
        var middle = sorted.Count / 2;
        if (sorted.Count % 2 == 1)
        {
            return sorted[middle];
        }

        return Round((sorted[middle - 1] + sorted[middle]) / 2);
    }

    // Three decimals are enough for the AI to compare hours, and they keep the input short.
    static decimal Round(decimal value)
    {
        return Math.Round(value, 3, MidpointRounding.AwayFromZero);
    }

    sealed record LocalPrice(DateTime Local, decimal Price);
}
