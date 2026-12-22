using Grubbling.HomeModel;
using Grubbling.Planner;
using Grubbling.Rules;

namespace Grubbling.DayPlans;

// What the day plan's steps will draw, so the goals can keep clear of them under the home's power limit. Only a step that
// switches its device on counts, such as a car charger's. A new setting on a heat pump says nothing about its draw. Pure.
public static class DayPlanLoads
{
    // exceptEntityId is the goal's own device, which cannot be in its own way. Empty when the home has no power limit.
    public static List<PlannedLoad> Of(DayPlan? plan, List<Instruction> adjustments, HomeData home, string? exceptEntityId)
    {
        if (plan is null || home.Energy.MaxPowerKw is null)
        {
            return [];
        }

        var loads = new List<PlannedLoad>();
        foreach (var step in plan.Steps.Where(step => step.EntityId != exceptEntityId))
        {
            var adjustment = adjustments.FirstOrDefault(instruction => instruction.Id == step.InstructionId)?.Adjustment;
            if (adjustment is not null && KwOf(adjustment, home) is { } kw)
            {
                loads.Add(new PlannedLoad(step.StartUtc, step.EndUtc, kw, FromDayPlan: true));
            }
        }

        return loads;
    }

    // Null when the device is not switched on by its steps, or when its draw is not known.
    static decimal? KwOf(Adjustment adjustment, HomeData home)
    {
        if (adjustment.Quota is null && adjustment.Runs is null && !adjustment.OnWhenExpensive)
        {
            return null;
        }

        // A quota in kWh already says how much an hour gives, which is the draw in kW.
        var perHour = adjustment.Quota is { Unit: QuotaUnits.Kwh, PerHour: > 0 } quota ? quota.PerHour : (decimal?)null;
        return PlannedLoads.KwOf(adjustment.EntityId, home) ?? perHour;
    }
}
