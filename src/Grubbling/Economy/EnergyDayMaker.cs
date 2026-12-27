using System.Globalization;
using Grubbling.HomeAssistant;
using Grubbling.Planner;

namespace Grubbling.Economy;

// What one device's energy cost over one day, from its energy sensor's history and the day's prices. A switch with no
// such sensor is estimated from how long it was on and the power the user gave it. Pure.
//
// The sensor counts kWh up. Each rise between two readings is put in the hour of the later reading. A fall is the sensor
// starting again from zero (a daily or monthly counter), so the new reading itself is the rise. The cost is each hour's
// kWh times that hour's average price. AverageCost is the same kWh at the day's average price: what the energy would have
// cost if it had been spread so that its timing neither helped nor hurt. Moved is the difference. It is not a saving:
// nobody knows what the device would have used without Grubbling. It says how well the use was timed.
public static class EnergyDayMaker
{
    // Null when the readings say nothing, or the unit is not an energy unit. Cost and AverageCost are null when the
    // prices do not cover the whole day.
    public static EnergyFigures? Make(List<EntityState> history, string? unit, DateTimeOffset dayStartUtc, DateTimeOffset dayEndUtc, List<PriceSlot> prices)
    {
        if (ToKwh(unit) is not { } factor)
        {
            return null;
        }

        var readings = Readings(history, factor);
        if (readings.Count < 2)
        {
            return null;
        }

        return FiguresOf(PerHour(readings, dayStartUtc, dayEndUtc), dayStartUtc, dayEndUtc, prices);
    }

    // An estimate for a switch: the time it was on, times its power. Null when the history never shows it on or off.
    public static EnergyFigures? FromOnTime(List<EntityState> history, decimal powerKw, DateTimeOffset dayStartUtc, DateTimeOffset dayEndUtc, List<PriceSlot> prices)
    {
        var states = history.OrderBy(item => item.LastChanged).ToList();
        if (!states.Any(state => state.State is "on" or "off"))
        {
            return null;
        }

        var perHour = new Dictionary<DateTimeOffset, decimal>();
        for (var i = 0; i < states.Count; i++)
        {
            if (states[i].State != "on")
            {
                continue;
            }

            var from = Times.Later(states[i].LastChanged, dayStartUtc);
            var next = i + 1 < states.Count ? states[i + 1].LastChanged : dayEndUtc;
            var to = next < dayEndUtc ? next : dayEndUtc;
            AddOnTime(perHour, from, to, powerKw, dayStartUtc);
        }

        return FiguresOf(perHour, dayStartUtc, dayEndUtc, prices);
    }

    // Splits one stretch at the hours, so each part gets its own hour's price.
    static void AddOnTime(Dictionary<DateTimeOffset, decimal> perHour, DateTimeOffset from, DateTimeOffset to, decimal powerKw, DateTimeOffset dayStartUtc)
    {
        while (from < to)
        {
            var hour = HourOf(from, dayStartUtc);
            var end = hour.AddHours(1) < to ? hour.AddHours(1) : to;
            perHour[hour] = perHour.GetValueOrDefault(hour) + powerKw * (decimal)(end - from).TotalHours;
            from = end;
        }
    }

    static DateTimeOffset HourOf(DateTimeOffset at, DateTimeOffset dayStartUtc)
    {
        return dayStartUtc.AddHours(Math.Floor((at - dayStartUtc).TotalHours));
    }

    static EnergyFigures FiguresOf(Dictionary<DateTimeOffset, decimal> perHour, DateTimeOffset dayStartUtc, DateTimeOffset dayEndUtc, List<PriceSlot> prices)
    {
        var kwh = perHour.Values.Sum();
        if (!PriceCoverage.Covers(prices, dayStartUtc, dayEndUtc))
        {
            return new EnergyFigures(kwh, null, null);
        }

        var cost = perHour.Sum(hour => hour.Value * PriceCost.Of(prices, hour.Key, hour.Key.AddHours(1)));
        var dayHours = (decimal)(dayEndUtc - dayStartUtc).TotalHours;
        var dayAverage = PriceCost.Of(prices, dayStartUtc, dayEndUtc) / dayHours;
        return new EnergyFigures(kwh, cost, kwh * dayAverage);
    }

    // kWh is 1, Wh and MWh are scaled. Anything else is not energy.
    internal static decimal? ToKwh(string? unit)
    {
        return unit switch
        {
            "kWh" => 1m,
            "Wh" => 0.001m,
            "MWh" => 1000m,
            _ => null
        };
    }

    // The numeric readings, oldest first. Unavailable and unknown states are left out.
    static List<(DateTimeOffset At, decimal Kwh)> Readings(List<EntityState> history, decimal factor)
    {
        var readings = new List<(DateTimeOffset At, decimal Kwh)>();
        foreach (var state in history.OrderBy(item => item.LastChanged))
        {
            if (decimal.TryParse(state.State, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
            {
                readings.Add((state.LastChanged, value * factor));
            }
        }

        return readings;
    }

    // The kWh of each hour of the day, keyed by the hour's start in UTC. Rises outside the day are left out.
    static Dictionary<DateTimeOffset, decimal> PerHour(List<(DateTimeOffset At, decimal Kwh)> readings, DateTimeOffset dayStartUtc, DateTimeOffset dayEndUtc)
    {
        var perHour = new Dictionary<DateTimeOffset, decimal>();
        for (var i = 1; i < readings.Count; i++)
        {
            var (at, value) = readings[i];
            if (at < dayStartUtc || at >= dayEndUtc)
            {
                continue;
            }

            var previous = readings[i - 1].Kwh;
            var rise = value >= previous ? value - previous : value;
            var hour = HourOf(at, dayStartUtc);
            perHour[hour] = perHour.GetValueOrDefault(hour) + rise;
        }

        return perHour;
    }
}

// One device's energy over one day. Cost and AverageCost are in the price's currency, null when the prices had gaps.
public sealed record EnergyFigures(decimal Kwh, decimal? Cost, decimal? AverageCost);
