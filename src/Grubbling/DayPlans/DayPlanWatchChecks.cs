using Grubbling.HomeAssistant;
using Grubbling.HomeModel;

namespace Grubbling.DayPlans;

// Checks the AI's watch items. An item must name a device the plan knows and give a number to watch. The rest is dropped.
// Pure.
public static class DayPlanWatchChecks
{
    public const int MaxItems = 5;

    // How far under the floor a watch on a device that runs in turns lies at the highest.
    public const decimal RunsMargin = 1m;

    public static List<DayPlanWatch> Check(List<ReadWatch> items, DayPlanInput input)
    {
        var known = KnownEntities(input);

        return items
            .Where(item => item.EntityId is not null && known.Contains(item.EntityId))
            .Where(item => item.Below is not null || item.Above is not null)
            .Take(MaxItems)
            .Select(item => new DayPlanWatch(item.EntityId!, BelowOf(item, input), item.Above, item.Reason))
            .ToList();
    }

    // A place heated in runs moves up and down past its floor all day, and each time a watch there fired, a new plan was
    // paid for. Its floor is kept by the runs and by code, so its watch only tells of a real fall. A sensor that also
    // guards a device of another kind keeps the limit the AI gave.
    static decimal? BelowOf(ReadWatch item, DayPlanInput input)
    {
        var guarded = input.Adjustments
            .Where(adjustment => adjustment.GuardSensors.Any(sensor => sensor.EntityId == item.EntityId))
            .ToList();

        if (item.Below is not { } below || guarded.Count == 0 || guarded.Any(adjustment => adjustment.Runs is null || adjustment.GuardBelow is null))
        {
            return item.Below;
        }

        var highest = guarded.Min(adjustment => adjustment.GuardBelow!.Value) - RunsMargin;
        return Math.Min(below, highest);
    }

    // Marks each item that is already true now, so a plan made while a condition holds does not fire for it.
    public static List<DayPlanWatch> MarkTrueNow(List<DayPlanWatch> items, Dictionary<string, HomeDevice> devices)
    {
        return items
            .Select(item => item with { TrueWhenMade = IsTrueNow(item, devices) })
            .ToList();
    }

    // True when the device's number is past one of the item's limits. A device with no number is never past one.
    public static bool Crosses(DayPlanWatch item, decimal value)
    {
        return (item.Below is { } below && value < below)
            || (item.Above is { } above && value > above);
    }

    static bool IsTrueNow(DayPlanWatch item, Dictionary<string, HomeDevice> devices)
    {
        if (!devices.TryGetValue(item.EntityId, out var device))
        {
            return false;
        }

        return StateValues.NumberOf(device.State) is { } value && Crosses(item, value);
    }

    // The devices the plan may watch: the adjustments' own devices, their guard sensors and the outdoor sensors.
    static HashSet<string> KnownEntities(DayPlanInput input)
    {
        var known = new HashSet<string>(StringComparer.Ordinal);
        foreach (var adjustment in input.Adjustments)
        {
            known.Add(adjustment.EntityId);
            known.UnionWith(adjustment.GuardSensors.Select(sensor => sensor.EntityId));
        }

        known.UnionWith(input.Outdoor.Select(sensor => sensor.EntityId));
        return known;
    }
}
