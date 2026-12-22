using System.Globalization;

namespace Grubbling.Agents;

// How the agents' text shows times and long answers. Shared by the tools, the run and the timeline.
public static class AgentFormat
{
    const string LocalFormat = "yyyy-MM-dd HH:mm";

    // The suffix that tells the AI an answer was cut, so it knows the text is not whole.
    public const string CutMark = "(cut)";

    // A time in the home's zone, such as "2026-11-06 07:00". The date is kept, because a run can read another day.
    public static string Local(DateTimeOffset utc, TimeZoneInfo zone)
    {
        return TimeZoneInfo.ConvertTime(utc, zone).ToString(LocalFormat, CultureInfo.InvariantCulture);
    }

    // The text up to the limit, with the cut mark when something was left out. Text within the limit is returned as it is.
    public static string Cut(string text, int limit)
    {
        return text.Length <= limit ? text : text[..limit] + CutMark;
    }
}
