using Grubbling.Executor;
using Grubbling.Planner;
using Grubbling.Prices;

namespace Grubbling.DayPlans;

// The facts behind a day plan's log entry: one line per kept step, and one per struck step. Pure.
public static class DayPlanLog
{
    public static List<LogDetail> Details(DayPlan plan, TimeZoneInfo zone)
    {
        var details = new List<LogDetail>();

        foreach (var step in plan.Steps)
        {
            var when = $"{DayWord(step.StartUtc, plan.Day, zone)}{PlanText.Clock(step.StartUtc, zone)}–{PlanText.Clock(step.EndUtc, zone)}";
            var what = step.TurnsOn ? "On" : DayPlanText.Degrees(step.Value);
            details.Add(new LogDetail(when, $"{what} — {step.Reason}"));
        }

        foreach (var strike in plan.Struck)
        {
            details.Add(new LogDetail("Struck", $"{strike.Summary} — {strike.Reason}"));
        }

        return details;
    }

    // A step that starts on the day after the plan's day says so, because the time alone would read as today.
    static string DayWord(DateTimeOffset startUtc, DateOnly planDay, TimeZoneInfo zone)
    {
        var startDay = PriceTime.DateOf(startUtc, zone);
        return startDay > planDay ? "Tomorrow " : string.Empty;
    }
}
