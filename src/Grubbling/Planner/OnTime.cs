using Grubbling.HomeAssistant;

namespace Grubbling.Planner;

// How long a device was running in a window, from its state history. Pure: the caller passes in the history.
public static class OnTime
{
    // Every other state counts as running, so "on", "heat", "eco" and "electric" all do. Off and idle mean the device is
    // not running. Unavailable and unknown are checked separately, the same way every other check treats them.
    static readonly HashSet<string> NotRunning = new(StringComparer.OrdinalIgnoreCase)
    {
        "off",
        "idle",
        ""
    };

    // The stretches inside the window in which the device was running, oldest first. History is oldest first. The state
    // before fromUtc may be in it, because that state runs into the window. Each state lasts until the next one starts,
    // and the last state lasts until toUtc.
    public static List<TimeBlock> RunningBlocks(List<EntityState> history, DateTimeOffset fromUtc, DateTimeOffset toUtc)
    {
        var blocks = new List<TimeBlock>();

        for (var i = 0; i < history.Count; i++)
        {
            if (!IsRunning(history[i].State))
            {
                continue;
            }

            var start = Times.Later(history[i].LastChanged, fromUtc);
            var end = Times.Earlier(i + 1 < history.Count ? history[i + 1].LastChanged : toUtc, toUtc);
            if (end > start)
            {
                blocks.Add(new TimeBlock(start, end));
            }
        }

        return blocks;
    }

    public static decimal HoursOf(List<TimeBlock> blocks)
    {
        var ticks = blocks.Sum(block => (block.EndUtc - block.StartUtc).Ticks);
        return ticks / (decimal)TimeSpan.TicksPerHour;
    }

    public static bool IsRunning(string state)
    {
        return !StateValues.IsPlaceholder(state) && !NotRunning.Contains(state);
    }

    // The planner asks this about the device as it is now. A device that is missing counts as not on.
    public static bool IsOn(EntityState? state)
    {
        return state is not null && IsRunning(state.State);
    }
}
