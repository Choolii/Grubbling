using System.Globalization;

namespace Grubbling.DayPlans;

// The plan made before this one, as the AI reads it: its outlook, and its steps that have not ended yet, written the way
// the AI writes its own steps. A new plan is made because something changed, not to start over, so the AI reads what was
// thought and what is under way, such as a pre-heat in the middle of the night, and keeps it unless the change gives a
// reason. Pure.
public static class DayPlanEarlier
{
    // Older than this, the plan says nothing about now.
    public static readonly TimeSpan MaxAge = TimeSpan.FromHours(36);

    const string DayFormat = "yyyy-MM-dd";

    const string TimeFormat = "HH:mm";

    // Null when there is no earlier plan, or it is too old.
    public static EarlierPlanInput? Of(DayPlan? earlier, DateTimeOffset nowUtc, TimeZoneInfo zone)
    {
        if (earlier is null || nowUtc - earlier.MadeAtUtc > MaxAge)
        {
            return null;
        }

        var steps = earlier.Steps
            .Where(step => step.EndUtc > nowUtc)
            .OrderBy(step => step.StartUtc)
            .Select(step => StepOf(step, zone))
            .ToList();

        var made = TimeZoneInfo.ConvertTime(earlier.MadeAtUtc, zone).ToString($"{DayFormat} {TimeFormat}", CultureInfo.InvariantCulture);
        return new EarlierPlanInput(made, earlier.Outlook, steps);
    }

    // The date is the start's local day. A step that ends at midnight ends at "00:00", as in the AI's own answer.
    static EarlierStep StepOf(DayPlanStep step, TimeZoneInfo zone)
    {
        var start = TimeZoneInfo.ConvertTime(step.StartUtc, zone);
        var end = TimeZoneInfo.ConvertTime(step.EndUtc, zone);
        return new EarlierStep(
            step.InstructionId,
            start.ToString(DayFormat, CultureInfo.InvariantCulture),
            start.ToString(TimeFormat, CultureInfo.InvariantCulture),
            end.ToString(TimeFormat, CultureInfo.InvariantCulture),
            step.Value,
            step.Reason);
    }
}

// The earlier plan as the AI reads it. Made is the local time it was made, "yyyy-MM-dd HH:mm". Steps may be empty.
public sealed record EarlierPlanInput(string Made, string Outlook, List<EarlierStep> Steps);

public sealed record EarlierStep(string InstructionId, string Date, string Start, string End, decimal Value, string Reason);
