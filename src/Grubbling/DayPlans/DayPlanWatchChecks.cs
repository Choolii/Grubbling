using Grubbling.HomeAssistant;
using Grubbling.HomeModel;

namespace Grubbling.DayPlans;

// Checks the AI's watch items. An item must name a device the plan knows and give a number to watch. The rest is dropped.
// Pure.
public static class DayPlanWatchChecks
{
    public const int MaxItems = 5;

    public static List<DayPlanWatch> Check(List<ReadWatch> items, DayPlanInput input)
    {
        var known = KnownEntities(input);

        return items
            .Where(item => item.EntityId is not null && known.Contains(item.EntityId))
            .Where(item => item.Below is not null || item.Above is not null)
            .Take(MaxItems)
            .Select(item => new DayPlanWatch(item.EntityId!, item.Below, item.Above, item.Reason))
            .ToList();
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
