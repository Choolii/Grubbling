namespace Grubbling.Switches;

// Pairs each "on" with the "off" that ended it, and works out how long a device was on. Pure: the caller passes the history.
public static class SwitchRuns
{
    // Minutes from the newest "on" of the device to offUtc. Null when the newest switch of the device is not an "on",
    // because then the "on" that started the run is not known, such as after a restart with the device already on.
    public static int? MinutesOn(List<DeviceSwitch> history, string entityId, DateTimeOffset offUtc)
    {
        var newest = history.LastOrDefault(item => item.EntityId == entityId);
        if (newest is null || newest.State != SwitchReading.On)
        {
            return null;
        }

        return (int)Math.Max(0, (offUtc - newest.TimeUtc).TotalMinutes);
    }

    // Every stretch that ended in the history, oldest first. An "off" with no "on" before it is left out.
    public static List<SwitchRun> Of(List<DeviceSwitch> history)
    {
        var runs = new List<SwitchRun>();
        var openOn = new Dictionary<string, DeviceSwitch>();

        foreach (var item in history.OrderBy(item => item.TimeUtc))
        {
            if (item.State == SwitchReading.On)
            {
                openOn[item.EntityId] = item;
                continue;
            }

            if (openOn.Remove(item.EntityId, out var on) && item.MinutesOn is { } minutes)
            {
                runs.Add(new SwitchRun(item.EntityId, on.TimeUtc, minutes, on.Cause));
            }
        }

        return runs;
    }
}
