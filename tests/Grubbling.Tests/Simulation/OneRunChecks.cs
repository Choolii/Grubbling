namespace Grubbling.Tests.Simulation;

// The checks of a goal that must run in one go (DeviceGoal.OneRun). On each day the goal covers, the device runs exactly
// once. Each deadline gets one unbroken run inside its window (never split), and that run lasts as long as the goal asks
// (never stopped early).
public static class OneRunChecks
{
    public static List<string> Failures(HomeSimulation simulation, IReadOnlyList<DeadlineResult> deadlines)
    {
        var failures = new List<string>();
        foreach (var goal in simulation.Goals.Where(goal => goal.OneRun))
        {
            var runs = RunPeriods.Of(simulation.Home.History(goal.EntityId), simulation.End);
            failures.AddRange(RunsPerDay(simulation, goal, runs));
            failures.AddRange(RunsPerDeadline(goal, runs, deadlines));
        }

        return failures;
    }

    static List<string> RunsPerDay(HomeSimulation simulation, DeviceGoal goal, List<RunPeriod> runs)
    {
        var failures = new List<string>();
        foreach (var day in simulation.Days.Where(goal.CoversDay))
        {
            var count = runs.Count(run => SimulationClock.DateOf(run.Start) == day);
            if (count != 1)
            {
                failures.Add($"{goal.Name} ran {count} times on {SimulationClock.DayText(day)}, one run a day is expected.");
            }
        }

        return failures;
    }

    static List<string> RunsPerDeadline(DeviceGoal goal, List<RunPeriod> runs, IReadOnlyList<DeadlineResult> deadlines)
    {
        var failures = new List<string>();
        foreach (var deadline in deadlines.Where(item => item.Device.EntityId == goal.EntityId))
        {
            var window = deadline.Window;
            var inside = runs.Where(run => run.Start >= window.StartUtc && run.Start < window.DeadlineUtc).ToList();
            if (inside.Count != 1)
            {
                failures.Add($"{deadline.Label}: it ran {inside.Count} times in its window, one unbroken run was expected.");
                continue;
            }

            var length = RunPeriods.HoursOf(inside[0].End - inside[0].Start);
            if (length < goal.RunHours)
            {
                failures.Add($"{deadline.Label}: its run was stopped after {length:0.00} h, and {goal.RunHours:0.00} h were needed.");
            }
        }

        return failures;
    }
}
