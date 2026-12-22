using Grubbling.Executor;

namespace Grubbling.Planner;

// The facts of one window that the plan log shows under the plan: the deadline, what the device still needs, the times
// it chose, and the prices behind the choice. Only numbers the planner already has are written down here. Pure.
public static class WindowFacts
{
    // The first two facts of every window. A window that is already done still names its deadline, so the log reads in order.
    public static List<LogDetail> Start(GoalWindow window, TimeSpan need, PlanContext context)
    {
        return
        [
            new LogDetail("Deadline", PlanText.DayAndTime(window.DeadlineUtc, context.Zone)),
            new LogDetail("Need", NeedText(need, context.OneRun))
        ];
    }

    // Empty when nothing was chosen, so the log never shows an empty "Chosen".
    public static List<LogDetail> Chosen(List<TimeBlock> blocks, TimeZoneInfo zone)
    {
        if (blocks.Count == 0)
        {
            return [];
        }

        var times = blocks.Select(block => $"{PlanText.Clock(block.StartUtc, zone)}–{PlanText.Clock(block.EndUtc, zone)}");
        return [new LogDetail("Chosen", string.Join(", ", times))];
    }

    // The average of the chosen times, next to the average of the whole window, in the same unit as the prices.
    public static LogDetail Average(decimal average, decimal windowAverage, string? unit)
    {
        var unitText = unit is null ? string.Empty : $" {unit}";
        return new LogDetail("Average price", $"{PlanText.Price(average)}{unitText}, window {PlanText.Price(windowAverage)}");
    }

    public static LogDetail Prices(string text)
    {
        return new LogDetail("Prices", text);
    }

    static string NeedText(TimeSpan need, bool oneRun)
    {
        if (need <= TimeSpan.Zero)
        {
            return "already done";
        }

        var hours = $"{PlanText.Hours(need)} h";
        return oneRun ? $"{hours} in one run" : hours;
    }
}
