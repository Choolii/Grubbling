using Grubbling.Rules;
using Grubbling.Switches;

namespace Grubbling.Reviews;

// Finds the run of each device on the day that stood out. A run stands out when it is longer than twice the device's usual
// run, or longer than a limit on the device allows. The usual run is the median of the device's earlier runs, and it is only
// judged when there are at least MinEarlierRuns of them. Pure: the caller passes in the stored switches and the instructions.
public static class LongRuns
{
    public const int MinEarlierRuns = 3;
    public const double MedianFactor = 2;

    public static List<DeviceLongRun> On(
        DateOnly day,
        TimeZoneInfo zone,
        List<DeviceSwitch> switches,
        List<Instruction> instructions,
        Dictionary<string, string?> names)
    {
        var runs = SwitchRuns.Of(switches);
        var found = new List<DeviceLongRun>();

        foreach (var group in runs.Where(run => ReviewClock.LocalDay(run.OnUtc, zone) == day).GroupBy(run => run.EntityId))
        {
            var longest = group.MaxBy(run => run.Minutes)!;
            var earlier = EarlierMinutes(runs, longest.EntityId, day, zone);
            if (!IsLong(longest.Minutes, earlier, LimitMinutesOf(longest.EntityId, instructions)))
            {
                continue;
            }

            found.Add(new DeviceLongRun(
                longest.EntityId,
                names.GetValueOrDefault(longest.EntityId),
                longest.OnUtc,
                longest.Minutes,
                longest.Cause));
        }

        return found;
    }

    static List<double> EarlierMinutes(List<SwitchRun> runs, string entityId, DateOnly day, TimeZoneInfo zone)
    {
        return runs
            .Where(run => run.EntityId == entityId && ReviewClock.LocalDay(run.OnUtc, zone) < day)
            .Select(run => (double)run.Minutes)
            .ToList();
    }

    // A limit always wins: a run longer than the limit allows stood out, whatever the usual run was.
    static bool IsLong(int minutes, List<double> earlier, int? limitMinutes)
    {
        if (limitMinutes is { } allowed && minutes > allowed)
        {
            return true;
        }

        if (earlier.Count < MinEarlierRuns)
        {
            return false;
        }

        return minutes > MedianFactor * Median(earlier);
    }

    static double Median(List<double> values)
    {
        var sorted = values.Order().ToList();
        var middle = sorted.Count / 2;
        if (sorted.Count % 2 == 1)
        {
            return sorted[middle];
        }

        return (sorted[middle - 1] + sorted[middle]) / 2;
    }

    // The shortest limit on the device, or null when no limit is set on it.
    static int? LimitMinutesOf(string entityId, List<Instruction> instructions)
    {
        return instructions
            .Select(instruction => RuleLimit.Of(instruction.Rule))
            .OfType<RuleLimit>()
            .Where(limit => limit.EntityId == entityId)
            .Select(limit => (int?)limit.Minutes)
            .Min();
    }
}
