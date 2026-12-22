using Grubbling.HomeModel;
using Grubbling.Rules;
using Grubbling.Solar;

namespace Grubbling.Planner;

// Works out the power side of a goal's plan from the home's settings, the plans the other goals have now, and the day plan. Pure.
public static class PlannedLoads
{
    // waiting holds the goals that will be planned later in this pass. Their old runs are about to be replaced, so only a
    // run that is under way counts for them. The goals planned later then plan around this one.
    public static PlanPower? PowerOf(
        Instruction goal,
        List<Instruction> goals,
        HashSet<string> waiting,
        PlannerStatus status,
        HomeData home,
        SolarPlan? solar,
        List<PlannedLoad> dayPlanLoads,
        DateTimeOffset nowUtc)
    {
        var entityId = goal.Goal?.EntityId;
        if (KwOf(entityId, home) is not { } deviceKw)
        {
            return null;
        }

        var loads = new List<PlannedLoad>();
        foreach (var other in goals)
        {
            // Two goals for one device draw its power once.
            if (other.Goal?.EntityId == entityId)
            {
                continue;
            }

            var runs = RunsOf(other, status, home);
            if (waiting.Contains(other.Id))
            {
                runs = runs.Where(run => run.StartUtc <= nowUtc && run.EndUtc > nowUtc).ToList();
            }

            loads.AddRange(runs);
        }

        loads.AddRange(dayPlanLoads);
        return new PlanPower(deviceKw, home.Energy.MaxPowerKw, loads, solar);
    }

    // What the goal's planned runs draw. Empty for a preview, which never switches anything, and when the draw is not known.
    public static List<PlannedLoad> RunsOf(Instruction goal, PlannerStatus status, HomeData home)
    {
        if (goal.PreviewOnly || KwOf(goal.Goal?.EntityId, home) is not { } kw)
        {
            return [];
        }

        var blocks = status.Get(goal.Id)?.Blocks ?? [];
        return blocks.Select(block => new PlannedLoad(block.StartUtc, block.EndUtc, kw)).ToList();
    }

    public static decimal? KwOf(string? entityId, HomeData home)
    {
        return home.Devices.FirstOrDefault(device => device.EntityId == entityId)?.PowerKw;
    }
}
