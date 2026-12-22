using System.Globalization;
using Grubbling.Prices;

namespace Grubbling.DayPlans;

// Reads the AI's day and times for steps and periods: "yyyy-MM-dd" in the home's zone, and "HH:mm" for the times. Pure.
public static class DayPlanTimes
{
    // Null when the text is not a date.
    public static DateOnly? DateOf(string? text)
    {
        return DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            ? day
            : null;
    }

    // Both times are local times in the home's zone, and they are read as UTC here. Null when a part does not parse,
    // or when the local time does not exist, such as 02:30 on the night the clocks go forward.
    // A span cannot cross midnight, so an end of 00:00 means the midnight that closes the day.
    public static (DateTimeOffset Start, DateTimeOffset End)? SpanOf(string? date, string? start, string? end, TimeZoneInfo zone)
    {
        if (DateOf(date) is not { } day)
        {
            return null;
        }

        var endsAtMidnight = EndsAtMidnight(day, start, end);

        var startUtc = LocalToUtc(day, start, zone, 0);
        var endUtc = endsAtMidnight ? LocalToUtc(day, "00:00", zone, 1) : LocalToUtc(day, end, zone, 0);
        if (startUtc is null || endUtc is null)
        {
            return null;
        }

        return (startUtc.Value, endUtc.Value);
    }

    // The AI is asked to write "00:00" for the midnight that closes the day. It sometimes writes "24:00", or the next day's
    // date, for the same midnight. All three are read alike, so such a step is not lost.
    static bool EndsAtMidnight(DateOnly day, string? start, string? end)
    {
        if (end == "00:00")
        {
            return start != "00:00";
        }

        return end == "24:00" || DateOf(end) == day.AddDays(1);
    }

    static DateTimeOffset? LocalToUtc(DateOnly day, string? time, TimeZoneInfo zone, int addDays)
    {
        if (!TimeOnly.TryParseExact(time, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var clock))
        {
            return null;
        }

        return PriceTime.LocalToUtc(zone, day.AddDays(addDays).ToDateTime(clock));
    }
}
