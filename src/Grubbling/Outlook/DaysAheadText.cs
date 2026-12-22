using System.Globalization;

namespace Grubbling.Outlook;

// The coming days as other readers see them: the AI's own input format, and the log's lines. Pure.
public static class DaysAheadText
{
    const string DayFormat = "yyyy-MM-dd";

    const string MadeFormat = "yyyy-MM-dd HH:mm";

    // The look as the AI reads it, from today on. Null when there is none, or the AI did not make it, so a failure is not
    // read as a judgment.
    public static DaysAheadLook? LookOf(DaysAhead? look, DateOnly today, TimeZoneInfo zone)
    {
        if (look is null || !look.FromAi)
        {
            return null;
        }

        var made = TimeZoneInfo.ConvertTime(look.MadeAtUtc, zone).ToString(MadeFormat, CultureInfo.InvariantCulture);
        return new DaysAheadLook(made, look.Summary, InputOf(look.Days.Where(day => day.Date >= today)));
    }

    static List<DayAheadInput> InputOf(IEnumerable<DayAhead> days)
    {
        return days
            .Select(day => new DayAheadInput(day.Date.ToString(DayFormat, CultureInfo.InvariantCulture), day.Kind, day.Note, day.Sure))
            .ToList();
    }

    // "Sat 6 Dec", for the log and the page.
    public static string DayName(DateOnly date)
    {
        return date.ToString("ddd d MMM", CultureInfo.InvariantCulture);
    }

    // "cheap, unsure — Windy weekend", for the log.
    public static string Line(DayAhead day)
    {
        var kind = day.Sure ? day.Kind : $"{day.Kind}, unsure";
        return day.Note.Length == 0 ? kind : $"{kind} — {day.Note}";
    }
}
