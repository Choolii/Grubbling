using Grubbling.Executor;
using Grubbling.Rules;

namespace Grubbling.Planner;

// Turns a goal's ReadyBy times into real deadlines, and each deadline into the window in which the device may run.
// Pure: the caller passes in the clock and the home's zone.
public static class GoalWindows
{
    // A window reaches back at most this far, so a device is not asked to run for a deadline days ahead.
    static readonly TimeSpan MaxWindow = TimeSpan.FromHours(24);

    // Returns the windows for deadlines in (now, now + horizon], sorted by deadline.
    public static List<GoalWindow> Build(Goal goal, DateTimeOffset nowUtc, TimeZoneInfo zone, TimeSpan horizon)
    {
        return Between(goal, nowUtc, nowUtc + horizon, zone);
    }

    // Returns the windows for deadlines in (fromUtc, toUtc], sorted by deadline. The planner looks ahead with this and
    // the goal checks look back with it, so the same deadline always gets the same window.
    public static List<GoalWindow> Between(Goal goal, DateTimeOffset fromUtc, DateTimeOffset toUtc, TimeZoneInfo zone)
    {
        var deadlines = AllDeadlines(goal, fromUtc, toUtc, zone);

        var windows = new List<GoalWindow>();
        for (var i = 0; i < deadlines.Count; i++)
        {
            var deadline = deadlines[i];
            if (deadline <= fromUtc || deadline > toUtc)
            {
                continue;
            }

            // The previous deadline is taken from the whole list, past ones included, so the first window in the horizon
            // still knows where the one before it ends.
            DateTimeOffset? previous = i > 0 ? deadlines[i - 1] : null;
            windows.Add(new GoalWindow(deadline, StartFor(deadline, previous)));
        }

        return windows;
    }

    // The window starts MaxWindow before the deadline, or at the previous deadline when that is later. Windows of two
    // deadlines never overlap, so the device does not run for two deadlines at once.
    static DateTimeOffset StartFor(DateTimeOffset deadline, DateTimeOffset? previous)
    {
        var earliest = deadline - MaxWindow;
        if (previous is not null && previous.Value > earliest)
        {
            return previous.Value;
        }

        return earliest;
    }

    // Every deadline from the day before fromUtc until the last day of toUtc, sorted, with repeats removed. The day before
    // is the first day needed: a window can start at the previous deadline, and that one is never more than a day back.
    static List<DateTimeOffset> AllDeadlines(Goal goal, DateTimeOffset fromUtc, DateTimeOffset toUtc, TimeZoneInfo zone)
    {
        var firstDay = TimeZoneInfo.ConvertTime(fromUtc, zone).Date.AddDays(-1);
        var lastDay = TimeZoneInfo.ConvertTime(toUtc, zone).Date;

        var deadlines = new List<DateTimeOffset>();
        for (var day = firstDay; day <= lastDay; day = day.AddDays(1))
        {
            if (!IsWantedDay(goal, day))
            {
                continue;
            }

            deadlines.AddRange(DeadlinesOnDay(goal, day, zone));
        }

        // A repeated ReadyBy time, or two times that land on the same instant after a clock change (02:30 and 03:30 on
        // the spring day), must not give two deadlines. Two equal deadlines would make a window of zero length.
        return deadlines
            .OrderBy(deadline => deadline)
            .DistinctBy(deadline => deadline)
            .ToList();
    }

    static List<DateTimeOffset> DeadlinesOnDay(Goal goal, DateTime day, TimeZoneInfo zone)
    {
        var deadlines = new List<DateTimeOffset>();
        if (goal.ReadyBy is null)
        {
            return deadlines;
        }

        foreach (var text in goal.ReadyBy)
        {
            // A time that does not parse is reported by validation. The planner just has no deadline for it.
            var time = ScheduleChecks.ParseClock(text);
            if (time is null)
            {
                continue;
            }

            var local = day + time.Value.ToTimeSpan();
            deadlines.Add(ToUtc(local, zone));
        }

        return deadlines;
    }

    // Converts a local clock time to UTC. The clocks change twice a year, so two local times are odd:
    // a time in the spring gap does not exist, and the clock jumps over it, so the first moment after the gap is used.
    // A time in the autumn repeat happens twice, and the first occurrence is used, so a deadline is not doubled.
    static DateTimeOffset ToUtc(DateTime local, TimeZoneInfo zone)
    {
        if (zone.IsInvalidTime(local))
        {
            return ToUtc(local.AddHours(1), zone);
        }

        if (zone.IsAmbiguousTime(local))
        {
            // The first occurrence is the summer one, which has the bigger offset, so it is the earlier moment in UTC.
            var summerOffset = zone.GetAmbiguousTimeOffsets(local).Max();
            return new DateTimeOffset(local, summerOffset).ToUniversalTime();
        }

        return new DateTimeOffset(local, zone.GetUtcOffset(local)).ToUniversalTime();
    }

    static bool IsWantedDay(Goal goal, DateTime day)
    {
        return Weekdays.IsAllowed(goal.Days, day.DayOfWeek);
    }
}
