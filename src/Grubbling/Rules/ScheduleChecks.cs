using System.Globalization;

namespace Grubbling.Rules;

// Times and days as the drafting prompt writes them: HH:mm in 24-hour time, and three-letter day names.
public static class ScheduleChecks
{
    // "HH:mm" with TryParseExact rejects "6:30" and "24:00". The prompt never asks for those, so they are errors.
    public static bool IsClockTime(string? text)
    {
        return ParseClock(text) is not null;
    }

    // Reads a time such as "06:30". Null when the text is not a time, so the caller decides what that means.
    public static TimeOnly? ParseClock(string? text)
    {
        if (text is null)
        {
            return null;
        }

        if (TimeOnly.TryParseExact(text, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
        {
            return time;
        }

        return null;
    }

    // Null means every day, which is fine. An empty list would mean no day at all, so that is a problem.
    public static void CheckDays(List<string>? days, Findings findings)
    {
        if (days is null)
        {
            return;
        }

        if (days.Count == 0)
        {
            findings.AddProblem("Pick at least one day, or leave days out to run every day.");
            return;
        }

        foreach (var day in days)
        {
            if (!Weekdays.IsValid(day))
            {
                findings.AddProblem($"'{day}' is not a day. Use mon, tue, wed, thu, fri, sat or sun.");
            }
        }
    }
}
