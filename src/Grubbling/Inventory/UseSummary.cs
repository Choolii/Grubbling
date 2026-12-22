using System.Globalization;
using Grubbling.HomeAssistant;
using Grubbling.Planner;

namespace Grubbling.Inventory;

// Turns a device's history and its power history into a DeviceUse. Pure: the caller passes in the history.
public static class UseSummary
{
    // An hour of the day counts as usual when it has at least half as much running time as the busiest hour.
    const int UsualShareDivisor = 2;

    public static DeviceUse Summarize(
        List<EntityState> deviceHistory,
        List<EntityState> powerHistory,
        string? powerUnit,
        DateTimeOffset fromUtc,
        DateTimeOffset toUtc,
        TimeZoneInfo zone)
    {
        var blocks = OnTime.RunningBlocks(deviceHistory, fromUtc, toUtc);
        var hours = Math.Round(OnTime.HoursOf(blocks), 1);
        return new DeviceUse(hours, UsualHours(blocks, zone), MedianKw(powerHistory, powerUnit, blocks));
    }

    // "mostly 01–04" for the longest run of usual hours, or "mostly 07" for one hour. Null when the device never ran.
    public static string? UsualHours(List<TimeBlock> blocks, TimeZoneInfo zone)
    {
        var minutes = MinutesPerHour(blocks, zone);
        var busiest = minutes.Max();
        if (busiest == 0)
        {
            return null;
        }

        var usual = Enumerable.Range(0, 24)
            .Select(hour => minutes[hour] > 0 && minutes[hour] * UsualShareDivisor >= busiest)
            .ToArray();

        var (first, last) = LongestRun(usual);
        if (first == last)
        {
            return $"mostly {first:00}";
        }

        return $"mostly {first:00}–{last:00}";
    }

    // Running time in each hour of the day, in the home's zone. Counted minute by minute, so a stretch over midnight or
    // over a change of clocks is split into the right hours.
    static int[] MinutesPerHour(List<TimeBlock> blocks, TimeZoneInfo zone)
    {
        var minutes = new int[24];
        foreach (var block in blocks)
        {
            for (var time = block.StartUtc; time < block.EndUtc; time = time.AddMinutes(1))
            {
                minutes[TimeZoneInfo.ConvertTime(time, zone).Hour]++;
            }
        }

        return minutes;
    }

    // The first and last hour of the longest run of true. A tie keeps the earlier run.
    static (int First, int Last) LongestRun(bool[] usual)
    {
        var best = (First: 0, Last: 0);
        var bestLength = 0;
        var start = -1;

        for (var hour = 0; hour <= usual.Length; hour++)
        {
            var on = hour < usual.Length && usual[hour];
            if (on && start < 0)
            {
                start = hour;
            }

            if (!on && start >= 0)
            {
                var length = hour - start;
                if (length > bestLength)
                {
                    bestLength = length;
                    best = (start, hour - 1);
                }

                start = -1;
            }
        }

        return best;
    }

    // The median of the power readings taken while the device was on. A power sensor reports in W or kW. Any other unit is
    // not read, because a guessed unit would give a wrong draw.
    static decimal? MedianKw(List<EntityState> powerHistory, string? powerUnit, List<TimeBlock> blocks)
    {
        var readings = new List<decimal>();
        foreach (var state in powerHistory)
        {
            if (!WhileRunning(state.LastChanged, blocks))
            {
                continue;
            }

            var kw = KwOf(state.State, powerUnit);
            if (kw is decimal value && value > 0)
            {
                readings.Add(value);
            }
        }

        if (readings.Count == 0)
        {
            return null;
        }

        readings.Sort();
        var middle = readings.Count / 2;
        var median = readings.Count % 2 == 1
            ? readings[middle]
            : (readings[middle - 1] + readings[middle]) / 2;

        return Math.Round(median, 2);
    }

    static bool WhileRunning(DateTimeOffset time, List<TimeBlock> blocks)
    {
        return blocks.Any(block => time >= block.StartUtc && time < block.EndUtc);
    }

    static decimal? KwOf(string state, string? unit)
    {
        if (!decimal.TryParse(state, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
        {
            return null;
        }

        return unit switch
        {
            "W" => value / 1000m,
            "kW" => value,
            _ => null
        };
    }
}
