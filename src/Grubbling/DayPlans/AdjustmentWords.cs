using Grubbling.Planner;

namespace Grubbling.DayPlans;

// The sentences about what Grubbling does with an adjustment: the card's line and the reasons in the log. Times are in the
// home's zone, so they match the plan the user sees.
public static class AdjustmentWords
{
    // "Now: lowered to 20 °C until 20:00, then back to 21 °C." While a change is made. "Skipped 17:00–20:00: ..." when a step
    // was skipped. Null when nothing is going on.
    public static string? StateLine(AdjustmentRecord record, TimeZoneInfo zone)
    {
        if (record.AppliedValue is { } applied)
        {
            var until = PlanText.Clock(record.StepEndUtc, zone);
            var normal = record.ReturnValue ?? applied;
            if (record.Returning)
            {
                return $"Now: {DayPlanText.Degrees(applied)}, on the way back to {DayPlanText.Degrees(normal)} step by step.";
            }

            return $"Now: {Verb(applied, normal)} to {DayPlanText.Degrees(applied)} until {until}, then back to {DayPlanText.Degrees(normal)}.";
        }

        if (record.Note is null)
        {
            return null;
        }

        if (record.EndedEarly)
        {
            return $"Ended early, planned {PlanText.Clock(record.StepStartUtc, zone)}–{PlanText.Clock(record.StepEndUtc, zone)}: {record.Note}";
        }

        return Skipped(record.StepStartUtc, record.StepEndUtc, record.Note, zone);
    }

    // "Skipped 17:00–20:00: Sovrum Master is 19.8 °C, under 20 °C."
    public static string Skipped(DateTimeOffset startUtc, DateTimeOffset endUtc, string note, TimeZoneInfo zone)
    {
        return $"Skipped {PlanText.Clock(startUtc, zone)}–{PlanText.Clock(endUtc, zone)}: {note}";
    }

    // "Ended early: Sovrum Master is 19.8 °C, under 20 °C."
    public static string EndedEarly(string problem)
    {
        return $"Ended early: {problem}";
    }

    // "Back to 21 °C: the planned change is over."
    public static string Restored(decimal value)
    {
        return $"Back to {DayPlanText.Degrees(value)}: the planned change is over.";
    }

    // "On the way back to 53 °C: it may only go up slowly."
    public static string RestoringSlowly(decimal value)
    {
        return $"On the way back to {DayPlanText.Degrees(value)}: it may only go up slowly.";
    }

    static string Verb(decimal applied, decimal normal)
    {
        if (applied < normal)
        {
            return "lowered";
        }

        return applied > normal ? "raised" : "set";
    }
}
