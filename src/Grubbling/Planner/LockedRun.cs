using Grubbling.HomeAssistant;
using Grubbling.Rules;

namespace Grubbling.Planner;

// The run that a OneRun device is in right now, which a replan keeps exactly as it is. Pure.
// Stopping a dishwasher halfway can leave dirty water in it. So a replan never moves or ends a run that has started.
public static class LockedRun
{
    // Returns the run to keep, or null when no run is locked. A run is locked while the device is on and the time is
    // inside the run. The block the last plan chose is kept with the same start and end. When no plan remembers it, as
    // after a restart or when a person started the device by hand, the run began when the device was switched on, so it
    // is one run of the whole length from that moment. A device on since long ago has a run that is already over, so
    // nothing is kept.
    public static TimeBlock? Find(Goal goal, EntityState? device, GoalPlan? previous, DateTimeOffset nowUtc)
    {
        if (!goal.OneRun || device is null || !OnTime.IsOn(device))
        {
            return null;
        }

        var remembered = previous?.Blocks.FirstOrDefault(block => IsRunning(block.StartUtc, block.EndUtc, nowUtc));
        if (remembered is not null)
        {
            return new TimeBlock(remembered.StartUtc, remembered.EndUtc);
        }

        var started = device.LastChanged;
        var end = started + TimeSpan.FromHours((double)goal.RunHours);
        return IsRunning(started, end, nowUtc) ? new TimeBlock(started, end) : null;
    }

    static bool IsRunning(DateTimeOffset start, DateTimeOffset end, DateTimeOffset nowUtc)
    {
        return start <= nowUtc && nowUtc < end;
    }
}
