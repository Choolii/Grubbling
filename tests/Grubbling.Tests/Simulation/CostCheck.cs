using System.Globalization;
using Grubbling.Planner;

namespace Grubbling.Tests.Simulation;

// Whether a deadline's runs cost no more than the cheapest hours would have. What was paid counts every run in the whole
// window, so running early, before the prices were out, costs points. The cheapest hours are the RunHours the goal asks
// for, picked from the span the planner could choose from. That span starts when the prices were all out. Only when
// they were out in time is the comparison a failure. Otherwise the difference is only reported.
public static class CostCheck
{
    public const decimal Tolerance = 0.01m;

    // The planner plans one minute after the prices come out.
    static readonly TimeSpan Lead = TimeSpan.FromMinutes(1);

    public static List<CostCase> Compare(HomeSimulation simulation, IReadOnlyList<DeadlineResult> deadlines)
    {
        return deadlines.Select(deadline => CompareOne(simulation, deadline)).ToList();
    }

    public static List<string> Failures(IEnumerable<CostCase> cases)
    {
        var failures = new List<string>();
        foreach (var item in cases)
        {
            if (!item.KnownInTime)
            {
                continue;
            }

            // A OneRun goal is never split, so the cheapest hours are no bar for it. Its single-run check below covers it.
            if (!item.Deadline.Device.OneRun && item.Extra > Allowance(item.Paid))
            {
                failures.Add($"{item.Deadline.Label}: the runs cost {item.Paid:0.00} SEK, but the cheapest {item.Deadline.Device.RunHours:0.00} h cost {item.Cheapest:0.00} SEK.");
            }

            // The planner never picks a run that is worse than the best single run, so paying more than that is a mistake.
            // A split is never dearer than the best single run either, since the cheapest pieces are the cheapest time.
            if (item.SingleRun is { } single && item.Paid > single + Tolerance)
            {
                failures.Add($"{item.Deadline.Label}: the runs cost {item.Paid:0.00} SEK, more than the cheapest single {item.Deadline.Device.RunHours:0.00} h run, {single:0.00} SEK.");
            }
        }

        return failures;
    }

    // The planner keeps one run unless a split saves MinSplitSaving of the run's cost. So a run may cost that much more
    // than the cheapest hours, and that is not a failure. Tolerance covers rounding on top of it.
    public static decimal Allowance(decimal paid)
    {
        return Tolerance + CheapestTime.MinSplitSaving * Math.Abs(paid);
    }

    public static List<string> Notes(IEnumerable<CostCase> cases)
    {
        var notes = new List<string>();
        foreach (var item in cases)
        {
            if (!item.KnownInTime)
            {
                var extra = item.Extra.ToString("0.00", CultureInfo.InvariantCulture);
                notes.Add($"  cost: {item.Deadline.Label} was planned without all its prices, {extra} SEK above the cheapest hours.");
            }
        }

        return notes;
    }

    static CostCase CompareOne(HomeSimulation simulation, DeadlineResult deadline)
    {
        var window = deadline.Window;
        var knownBy = simulation.Scenario.KnownBy(window.StartUtc, window.DeadlineUtc);
        var choiceStart = ChoiceStart(simulation, deadline, knownBy);

        var runs = RunPeriods.Of(simulation.Home.History(deadline.Device.EntityId), simulation.End);
        var paid = EnergyMath.PaidFor(runs, simulation.Scenario.Slots(window.StartUtc, window.DeadlineUtc), window.StartUtc, window.DeadlineUtc);
        var cheapest = EnergyMath.CheapestCost(
            simulation.Scenario.Slots(choiceStart, window.DeadlineUtc),
            choiceStart,
            window.DeadlineUtc,
            deadline.Device.RunHours);

        var singleRun = EnergyMath.CheapestSingleRunCost(
            simulation.Scenario.Slots(choiceStart, window.DeadlineUtc),
            choiceStart,
            window.DeadlineUtc,
            deadline.Device.RunHours);

        return new CostCase(deadline, knownBy is not null, paid, cheapest, singleRun);
    }

    // The planner chooses from the moment its prices were all out, and never before the simulation starts. Without all
    // the prices there is no such moment, so the full window is used, from the start of the simulation.
    static DateTimeOffset ChoiceStart(HomeSimulation simulation, DeadlineResult deadline, DateTimeOffset? knownBy)
    {
        var start = deadline.Window.StartUtc > simulation.Start ? deadline.Window.StartUtc : simulation.Start;
        if (knownBy is null)
        {
            return start;
        }

        var known = knownBy.Value + Lead;
        return known > start ? known : start;
    }
}

// One deadline's cost: what its window's runs cost, what the cheapest RunHours would have cost in the choice span, and the
// cheapest single unbroken run of RunHours in that span. SingleRun is null when no priced run that long fits.
public sealed record CostCase(DeadlineResult Deadline, bool KnownInTime, decimal Paid, decimal Cheapest, decimal? SingleRun)
{
    public decimal Extra => Paid - Cheapest;
}
