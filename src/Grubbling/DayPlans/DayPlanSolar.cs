using System.Globalization;
using Grubbling.Planner;
using Grubbling.Prices;
using Grubbling.Solar;

namespace Grubbling.DayPlans;

// The sun as the AI reads it: what is left of the forecast in each hour of today and tomorrow, after the home's own use
// and the goals' runs. The goals are planned first, so they take their share first. Pure.
public static class DayPlanSolar
{
    // Null when the user does not count solar, and when no sun is left.
    public static SolarInput? Of(SolarPlan? solar, List<PlannedLoad> goalRuns, DateTimeOffset nowUtc, TimeZoneInfo zone)
    {
        if (solar is null)
        {
            return null;
        }

        var tomorrow = PriceTime.DateOf(nowUtc, zone).AddDays(1);
        var days = solar.Hours
            .Where(hour => hour.StartUtc.AddHours(1) > nowUtc && PriceTime.DateOf(hour.StartUtc, zone) <= tomorrow)
            .Select(hour => hour with { Kwh = LeftOf(hour, solar, goalRuns) })
            .Where(hour => hour.Kwh > 0)
            .GroupBy(hour => PriceTime.DateOf(hour.StartUtc, zone))
            .OrderBy(day => day.Key)
            .Select(day => new SolarDay(day.Key, HoursOf(day, zone)))
            .ToList();

        return days.Count == 0 ? null : new SolarInput(solar.SellPrice, days);
    }

    // A run that touches the hour counts in full, so the AI is never promised too much.
    static decimal LeftOf(SolarHour hour, SolarPlan solar, List<PlannedLoad> goalRuns)
    {
        var goalsKw = goalRuns
            .Where(run => run.StartUtc < hour.StartUtc.AddHours(1) && run.EndUtc > hour.StartUtc)
            .Sum(run => run.PowerKw);
        return Math.Round(hour.Kwh - solar.HomeUseKw - goalsKw, 1);
    }

    // The hour that comes twice when the clock goes back is at night, so the first is enough.
    static Dictionary<string, decimal> HoursOf(IEnumerable<SolarHour> day, TimeZoneInfo zone)
    {
        return day
            .OrderBy(hour => hour.StartUtc)
            .GroupBy(hour => TimeZoneInfo.ConvertTime(hour.StartUtc, zone).ToString("HH", CultureInfo.InvariantCulture))
            .ToDictionary(group => group.Key, group => group.First().Kwh);
    }
}
