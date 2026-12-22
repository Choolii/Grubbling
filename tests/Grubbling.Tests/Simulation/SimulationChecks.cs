namespace Grubbling.Tests.Simulation;

// The checks a finished simulation must pass. Each returns plain-text failures, and an empty list means it passed.
public static class SimulationChecks
{
    // Two runs a day, each one an on and an off, is four switches. A goal with one deadline needs one run a day, and a
    // spike that splits the cheap night needs two. A goal with two deadlines needs two runs as well.
    public const int MaxSwitchesPerDay = 4;

    // A run may be a little over the hours it needs, because a planned start is one minute after the moment the planner
    // looked. More than this is a run nobody planned.
    public static readonly TimeSpan OverrunAllowance = TimeSpan.FromMinutes(2);

    public static async Task<List<string>> RunAllAsync(HomeSimulation simulation, IReadOnlyList<DeadlineResult> deadlines, IEnumerable<CostCase> costs)
    {
        var failures = new List<string>();
        failures.AddRange(MissedDeadlines(deadlines));
        failures.AddRange(Overruns(deadlines));
        failures.AddRange(RunsOnUncoveredDays(simulation));
        failures.AddRange(LeftOnAfterBlocks(simulation));
        failures.AddRange(await LeftOnAtEndAsync(simulation));
        failures.AddRange(FlappingSwitches(simulation));
        failures.AddRange(CostCheck.Failures(costs));
        return failures;
    }

    static List<string> MissedDeadlines(IReadOnlyList<DeadlineResult> deadlines)
    {
        return deadlines
            .Where(deadline => !deadline.Met)
            .Select(deadline => $"{deadline.Label}: it ran {deadline.OnHours:0.00} h in its window, and {deadline.Device.RunHours:0.00} h were needed.")
            .ToList();
    }

    static List<string> Overruns(IReadOnlyList<DeadlineResult> deadlines)
    {
        var allowed = RunPeriods.HoursOf(OverrunAllowance);

        return deadlines
            .Where(deadline => deadline.OnHours > deadline.Device.RunHours + allowed)
            .Select(deadline => $"{deadline.Label}: it ran {deadline.OnHours:0.00} h, more than the {deadline.Device.RunHours:0.00} h needed.")
            .ToList();
    }

    // A goal only runs on the days it covers, so a run on any other day is a run nobody asked for.
    static List<string> RunsOnUncoveredDays(HomeSimulation simulation)
    {
        var failures = new List<string>();

        foreach (var goal in simulation.Goals)
        {
            var runs = RunPeriods.Of(simulation.Home.History(goal.EntityId), simulation.End);
            foreach (var run in runs)
            {
                var day = SimulationClock.DateOf(run.Start);
                if (!goal.CoversDay(day))
                {
                    failures.Add($"{goal.Name} ran {SimulationClock.ClockText(run.Start)} on {SimulationClock.DayText(day)}, a day the goal does not cover.");
                }
            }
        }

        return failures;
    }

    // A planned turn_off that came due has to switch its device off in the same step. A device still on after that step
    // was left on after its planned block ended.
    static List<string> LeftOnAfterBlocks(HomeSimulation simulation)
    {
        var failures = new List<string>();

        foreach (var end in simulation.BlockEnds)
        {
            if (!end.StillOn)
            {
                continue;
            }

            var name = simulation.Goals.Single(goal => goal.EntityId == end.EntityId).Name;
            var day = SimulationClock.DayText(SimulationClock.DateOf(end.AtUtc));
            failures.Add($"{name} was still on at {SimulationClock.ClockText(end.AtUtc)} on {day}, after its planned block ended.");
        }

        return failures;
    }

    // After the last planned block the device is off. A device still on at the end is fine only while its turn_off is
    // still planned, which means its block is running as planned.
    static async Task<List<string>> LeftOnAtEndAsync(HomeSimulation simulation)
    {
        var failures = new List<string>();
        var planned = await simulation.PlannedAsync();

        foreach (var goal in simulation.Goals)
        {
            if (simulation.Home.StateOf(goal.EntityId) == "off")
            {
                continue;
            }

            var turnOffPlanned = planned.Any(action =>
                action.EntityId == goal.EntityId && action.Service.EndsWith(".turn_off", StringComparison.Ordinal));

            if (!turnOffPlanned)
            {
                failures.Add($"{goal.Name} is still on at the end, and no turn_off is planned for it.");
            }
        }

        return failures;
    }

    // Counts each device's switches per local day. The first history entry is the start state, not a switch.
    static List<string> FlappingSwitches(HomeSimulation simulation)
    {
        var failures = new List<string>();

        foreach (var goal in simulation.Goals)
        {
            var switchesByDay = simulation.Home.History(goal.EntityId)
                .Skip(1)
                .GroupBy(entry => SimulationClock.DateOf(entry.LastChanged));

            foreach (var day in switchesByDay)
            {
                if (day.Count() > MaxSwitchesPerDay)
                {
                    failures.Add($"{goal.Name} switched {day.Count()} times on {SimulationClock.DayText(day.Key)}, at most {MaxSwitchesPerDay} are expected.");
                }
            }
        }

        return failures;
    }
}
