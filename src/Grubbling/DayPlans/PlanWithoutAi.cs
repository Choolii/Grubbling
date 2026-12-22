using Grubbling.Rules;

namespace Grubbling.DayPlans;

// The plan when the AI gave no usable answer: what is left of the plan before it. That was the AI's own reasoning, and one
// missed answer must not end a change that is under way. The guards still stop it, and the AI is asked again (see
// DayPlanDue). With no step left, nothing is adjusted. Pure.
public static class PlanWithoutAi
{
    public static DayPlan Make(string trigger, DayPlanFacts facts, DayPlan? last, List<Instruction> active, string failure)
    {
        var steps = StepsLeft(last, active, facts.NowUtc);
        var effect = steps.Count > 0
            ? "The plan before it goes on until there is a new one."
            : "Nothing is adjusted until the next plan.";

        // The watch items stay, so one that came true is still told to the AI when it is asked again.
        return new DayPlan(
            Day: facts.Today,
            MadeAtUtc: facts.NowUtc,
            Trigger: trigger,
            Outlook: $"{failure} {effect}",
            Steps: steps,
            Struck: [],
            Watch: steps.Count > 0 ? last!.Watch : [],
            FromAi: false,
            ModelName: null,
            PriceFingerprint: facts.PriceFingerprint,
            AdjustmentsKey: facts.AdjustmentsKey)
        {
            Periods = steps.Count > 0 ? last!.Periods.Where(period => period.EndUtc > facts.NowUtc).ToList() : []
        };
    }

    // The steps that are not over, of the adjustments that are as they were. A step planned before the user edited its
    // instruction may break the new limits, so it is dropped.
    static List<DayPlanStep> StepsLeft(DayPlan? last, List<Instruction> active, DateTimeOffset nowUtc)
    {
        if (last is null)
        {
            return [];
        }

        var unchanged = DayPlanKeys.UnchangedIds(last.AdjustmentsKey, active);
        return last.Steps
            .Where(step => step.EndUtc > nowUtc && unchanged.Contains(step.InstructionId))
            .ToList();
    }
}
