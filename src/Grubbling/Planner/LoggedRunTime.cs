using Grubbling.Executor;

namespace Grubbling.Planner;

// How long Grubbling ran a device for one goal, from the action log. This is the fallback when Home Assistant has no
// history for the device. A turn_on that really went through starts a run, and the next turn_off that really went
// through ends it. A run that is still open counts until now. Dry runs and failed calls are not "ran" entries, so
// they count for nothing. Pure.
public static class LoggedRunTime
{
    // Each run on its own, oldest first, cut to the window from fromUtc to nowUtc. Several short runs stay several runs.
    // The entries are newest first, as the action log returns them.
    public static List<TimeBlock> Runs(
        List<LogEntry> entries,
        string instructionId,
        string entityId,
        DateTimeOffset fromUtc,
        DateTimeOffset nowUtc)
    {
        var runs = new List<TimeBlock>();
        DateTimeOffset? runStart = null;

        // Oldest first, so each turn_off meets the turn_on that started its run.
        var ours = entries
            .Reverse<LogEntry>()
            .Where(entry => entry.Kind == LogKinds.Ran && entry.InstructionId == instructionId && entry.EntityId == entityId);

        foreach (var entry in ours)
        {
            if (IsService(entry, "turn_on"))
            {
                runStart ??= entry.TimeUtc;
                continue;
            }

            if (IsService(entry, "turn_off") && runStart is { } start)
            {
                AddInside(runs, start, entry.TimeUtc, fromUtc, nowUtc);
                runStart = null;
            }
        }

        if (runStart is { } open)
        {
            AddInside(runs, open, nowUtc, fromUtc, nowUtc);
        }

        return runs;
    }

    // Adds the part of a run that is inside the window. A run that is not inside the window at all adds nothing.
    static void AddInside(List<TimeBlock> runs, DateTimeOffset start, DateTimeOffset end, DateTimeOffset fromUtc, DateTimeOffset toUtc)
    {
        var inside = new TimeBlock(Times.Later(start, fromUtc), Times.Earlier(end, toUtc));
        if (inside.EndUtc > inside.StartUtc)
        {
            runs.Add(inside);
        }
    }

    static bool IsService(LogEntry entry, string service)
    {
        return entry.Service is not null && entry.Service.EndsWith("." + service, StringComparison.Ordinal);
    }
}
