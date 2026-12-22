using Grubbling.DayPlans;
using Grubbling.Rules;

namespace Grubbling.Reviews;

// The lowerings of one local day, from the adjustment checks. A lowering belongs to the day it ended on, in the home's zone,
// the same day the timeline and the other facts use. Pure.
public static class AdjustmentReviews
{
    public static List<AdjustmentReview> On(
        DateOnly day,
        TimeZoneInfo zone,
        List<AdjustmentCheck> checks,
        List<Instruction> instructions,
        Dictionary<string, string?> names)
    {
        var guards = instructions.ToDictionary(instruction => instruction.Id, instruction => instruction.Adjustment?.GuardBelow);

        return checks
            .Where(check => ReviewClock.LocalDay(check.EndedUtc, zone) == day)
            .OrderBy(check => check.EndedUtc)
            .Select(check => ReviewOf(check, guards, names))
            .ToList();
    }

    static AdjustmentReview ReviewOf(AdjustmentCheck check, Dictionary<string, decimal?> guards, Dictionary<string, string?> names)
    {
        return new AdjustmentReview
        {
            InstructionId = check.InstructionId,
            EntityId = check.EntityId,
            Name = names.GetValueOrDefault(check.EntityId),
            StartUtc = check.StepStartUtc,
            PlannedEndUtc = check.PlannedEndUtc,
            EndedUtc = check.EndedUtc,
            AppliedValue = check.AppliedValue,
            ReturnValue = check.ReturnValue,
            How = check.How,
            AveragePrice = check.AveragePrice,
            DayAveragePrice = check.DayAveragePrice,
            Unit = check.Unit,
            LowestGuard = check.LowestGuard,
            GuardBelow = guards.GetValueOrDefault(check.InstructionId)
        };
    }
}
