using System.Globalization;
using Grubbling.Executor;

namespace Grubbling.Planner;

// The sentences the user reads about a plan. Times are HH:mm in the home's zone and devices are named by their
// friendly name, so nothing shows a UTC time or an entity id.
public static class PlanText
{
    // The day is named too, because a deadline or a run can fall on another day than the one the user is looking at.
    const string DayAndTimeFormat = "ddd HH:mm";

    // Added to a plan's line when its prices count the solar forecast, so they are not taken for the grid's.
    public const string WithSun = " The prices count your solar forecast.";

    // Added to a plan's line when the deadline could not be met under the home's power limit.
    public const string OverLimit = " It goes over the power limit, because there was no other time before the deadline.";

    // "06:30" in the home's zone, for a time of day in a line that already names the day.
    public static string Clock(DateTimeOffset utc, TimeZoneInfo zone)
    {
        return TimeZoneInfo.ConvertTime(utc, zone).ToString("HH:mm", CultureInfo.InvariantCulture);
    }

    // "Tue 06:30", in the home's zone. The day is the short English name, like the rest of the server text.
    public static string DayAndTime(DateTimeOffset utc, TimeZoneInfo zone)
    {
        return TimeZoneInfo.ConvertTime(utc, zone).ToString(DayAndTimeFormat, CultureInfo.InvariantCulture);
    }

    public static string AlreadyRan(string name, string time)
    {
        return $"{name}: already ran long enough for {time}.";
    }

    public static string NoTimeLeft(string name, string time)
    {
        return $"{name}: no time left before {time}.";
    }

    public static string NoSensor(string name, string time)
    {
        return $"{name}: no price sensor is set, so it runs right before {time}.";
    }

    public static string NoPrices(string name, string time)
    {
        return $"{name}: no prices yet, so it runs right before {time}.";
    }

    // A OneRun goal with less time before the deadline than its run needs. It starts now and finishes late.
    public static string LateOneRun(string name, string deadline, string start, string end)
    {
        return $"{name}: not enough time before {deadline}, so it runs in one go from {start} and finishes at {end}.";
    }

    // A OneRun goal whose whole run fits in no stretch of the window. It runs as one block right before the deadline.
    public static string NoRunInTime(string name, string time)
    {
        return $"{name}: no time for one unbroken run before {time}, so it runs right before it.";
    }

    // A OneRun device that is already in its run keeps it, so the user is told it runs to the end without a stop.
    public static string Locked(string name, string endTime)
    {
        return $"{name}: running in one go, kept until {endTime}.";
    }

    public static string Waiting(string name, string time)
    {
        return $"{name}: waiting for prices for {time}.";
    }

    // The unit is named once, after the chosen average. The window average is in the same unit.
    public static string Cheapest(string name, TimeSpan total, string time, decimal average, decimal windowAverage, string? unit)
    {
        var unitText = unit is null ? string.Empty : $" {unit}";
        return $"{name}: cheapest {Hours(total)} h before {time} "
            + $"(avg {Price(average)}{unitText}, the window averages {Price(windowAverage)}).";
    }

    // One line for the log: how many runs the plan has and when the next one starts.
    public static string Summary(string name, List<PlannedAction> actions, TimeZoneInfo zone)
    {
        var starts = actions
            .Where(action => action.Service.EndsWith(".turn_on", StringComparison.Ordinal))
            .Select(action => action.AtUtc)
            .ToList();

        if (starts.Count == 0)
        {
            return $"Planned {name}: no run in the plan.";
        }

        var next = DayAndTime(starts.Min(), zone);
        return $"Planned {name}: {RunCount(starts.Count)}, next at {next}.";
    }

    static string RunCount(int count)
    {
        return count == 1 ? "1 run" : $"{count} runs";
    }

    // Shared with the plan log, so a need reads the same there as on the plan.
    public static string Hours(TimeSpan span)
    {
        return Math.Round(span.TotalHours, 2).ToString("0.##", CultureInfo.InvariantCulture);
    }

    public static string Price(decimal value)
    {
        return value.ToString("0.00", CultureInfo.InvariantCulture);
    }
}
