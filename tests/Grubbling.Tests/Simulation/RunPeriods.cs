using Grubbling.HomeAssistant;

namespace Grubbling.Tests.Simulation;

// When a switch was on, worked out from its history. A period starts at a change to "on" and ends at the next change,
// or at the end of the simulation. The checks count hours with this and not with the planner's OnTime, so a mistake in
// the planner's own counting cannot hide itself. The fake home only ever says "on" or "off".
public static class RunPeriods
{
    public static List<RunPeriod> Of(List<EntityState> history, DateTimeOffset end)
    {
        var periods = new List<RunPeriod>();
        for (var i = 0; i < history.Count; i++)
        {
            if (history[i].State != "on")
            {
                continue;
            }

            var stop = i + 1 < history.Count ? history[i + 1].LastChanged : end;
            periods.Add(new RunPeriod(history[i].LastChanged, stop));
        }

        return periods;
    }

    // The hours the periods were on inside [fromUtc, toUtc).
    public static decimal HoursIn(List<RunPeriod> periods, DateTimeOffset fromUtc, DateTimeOffset toUtc)
    {
        decimal hours = 0;
        foreach (var period in periods)
        {
            var start = period.Start > fromUtc ? period.Start : fromUtc;
            var end = period.End < toUtc ? period.End : toUtc;

            if (end > start)
            {
                hours += HoursOf(end - start);
            }
        }

        return hours;
    }

    // Ticks divide exactly, so 1.1 hours stays 1.1 and is not rounded through a double.
    public static decimal HoursOf(TimeSpan span)
    {
        return (decimal)span.Ticks / TimeSpan.TicksPerHour;
    }
}

public sealed record RunPeriod(DateTimeOffset Start, DateTimeOffset End);
