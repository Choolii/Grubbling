using System.Globalization;
using Grubbling.Planner;

namespace Grubbling.Tests.Simulation;

// The deadlines of a goal, worked out here from the clock. The checks test the planner's windows, so they must not take
// their windows from the planner's own code. A deadline is the ready-by time on each day the goal covers. Its window
// starts 24 hours before it, or at the deadline before it when that is later, so no two windows overlap.
public static class DeadlineWindows
{
    static readonly TimeSpan Reach = TimeSpan.FromHours(24);

    // The windows whose deadlines fall in the simulated days, oldest first.
    public static List<GoalWindow> For(DeviceGoal goal, DateOnly firstDay, int days)
    {
        var start = SimulationClock.Midnight(firstDay);
        var end = SimulationClock.Midnight(firstDay.AddDays(days));

        // The day before is needed too, so the first window knows the deadline before it.
        var deadlines = DeadlinesOf(goal, firstDay.AddDays(-1), firstDay.AddDays(days - 1));

        var windows = new List<GoalWindow>();
        for (var i = 0; i < deadlines.Count; i++)
        {
            var deadline = deadlines[i];
            if (deadline <= start || deadline > end)
            {
                continue;
            }

            windows.Add(new GoalWindow(deadline, StartOf(deadlines, i)));
        }

        return windows;
    }

    static DateTimeOffset StartOf(List<DateTimeOffset> deadlines, int index)
    {
        var start = deadlines[index] - Reach;
        if (index > 0 && deadlines[index - 1] > start)
        {
            return deadlines[index - 1];
        }

        return start;
    }

    static List<DateTimeOffset> DeadlinesOf(DeviceGoal goal, DateOnly first, DateOnly last)
    {
        var deadlines = new List<DateTimeOffset>();
        for (var day = first; day <= last; day = day.AddDays(1))
        {
            if (!goal.CoversDay(day))
            {
                continue;
            }

            foreach (var text in goal.ReadyBy)
            {
                var time = TimeOnly.ParseExact(text, "HH:mm", CultureInfo.InvariantCulture);
                deadlines.Add(SimulationClock.At(day, time));
            }
        }

        return deadlines.OrderBy(deadline => deadline).ToList();
    }
}
