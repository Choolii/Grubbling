using Grubbling.DayPlans;
using Grubbling.Planner;
using Grubbling.Rules;

namespace Grubbling.Timeline;

// Each finished lowering is one check, at the moment it ended. Its title says how it ended, and its why says what the price
// was and how cold the guard sensors got. Pure: the caller passes in the checks, the instructions and the names.
public static class TimelineAdjustmentEvents
{
    public static List<TimelineEvent> From(
        IEnumerable<AdjustmentCheck> checks,
        List<Instruction> instructions,
        TimeZoneInfo zone,
        Dictionary<string, string?> names)
    {
        var guards = GuardsById(instructions);
        return checks.Select(check => Of(check, guards, zone, names)).ToList();
    }

    // The guard limit of each instruction, so a check can say whether the coldest reading stayed above it.
    static Dictionary<string, decimal?> GuardsById(List<Instruction> instructions)
    {
        return instructions.ToDictionary(instruction => instruction.Id, instruction => instruction.Adjustment?.GuardBelow);
    }

    static TimelineEvent Of(AdjustmentCheck check, Dictionary<string, decimal?> guards, TimeZoneInfo zone, Dictionary<string, string?> names)
    {
        var name = TimelineWords.NameOf(check.EntityId, names) ?? "The device";
        var when = $"{PlanText.Clock(check.StepStartUtc, zone)}–{PlanText.Clock(check.EndedUtc, zone)}";
        var title = $"{TitleStart(check.How)}: {name} {DayPlanText.Degrees(check.AppliedValue)}, {when}";

        return new TimelineEvent
        {
            TimeUtc = check.EndedUtc,
            Type = TimelineTypes.Check,
            Title = title,
            Why = WhyOf(check),
            EntityId = check.EntityId,
            InstructionId = check.InstructionId,
            Tint = TintOf(check, guards.GetValueOrDefault(check.InstructionId))
        };
    }

    static string TitleStart(string how)
    {
        return how switch
        {
            AdjustmentHow.EndedEarly => "Lowering ended early",
            AdjustmentHow.Manual => "Lowering left to you",
            _ => "Lowering over"
        };
    }

    // "Price 1.55 SEK/kWh during the lowering, 1.20 over the day. Coldest: Sovrum Master 20.2 °C." A part that is not known is left out.
    static string WhyOf(AdjustmentCheck check)
    {
        var parts = new List<string>();
        if (PriceSentence(check) is { } price)
        {
            parts.Add(price);
        }

        if (check.LowestGuard is { } coldest)
        {
            parts.Add($"Coldest: {coldest.Name} {DayPlanText.Degrees(coldest.Value)}.");
        }

        return string.Join(" ", parts);
    }

    static string? PriceSentence(AdjustmentCheck check)
    {
        var unit = check.Unit is null ? string.Empty : $" {check.Unit}";

        if (check.AveragePrice is { } average && check.DayAveragePrice is { } day)
        {
            return $"Price {PlanText.Price(average)}{unit} during the lowering, {PlanText.Price(day)} over the day.";
        }

        if (check.AveragePrice is { } alone)
        {
            return $"Price {PlanText.Price(alone)}{unit} during the lowering.";
        }

        if (check.DayAveragePrice is { } dayAlone)
        {
            return $"Price {PlanText.Price(dayAlone)}{unit} over the day.";
        }

        return null;
    }

    // Good when the lowering was put back and the coldest guard reading stayed at or above the guard. Bad when it ended early,
    // or when it was put back but the coldest reading was under the guard. Neutral when the person changed it by hand, or
    // when there is no reading or no guard to judge it by.
    static string TintOf(AdjustmentCheck check, decimal? guardBelow)
    {
        if (check.How == AdjustmentHow.EndedEarly)
        {
            return TimelineTints.Bad;
        }

        if (check.How != AdjustmentHow.Restored || check.LowestGuard is null || guardBelow is null)
        {
            return TimelineTints.Neutral;
        }

        return check.LowestGuard.Value >= guardBelow.Value ? TimelineTints.Good : TimelineTints.Bad;
    }
}
