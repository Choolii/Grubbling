namespace Grubbling.Rules;

// The three-letter day names that rules, goals and the drafting prompt use, and the check for whether a day is listed.
public static class Weekdays
{
    static readonly Dictionary<DayOfWeek, string> Names = new()
    {
        [DayOfWeek.Monday] = "mon",
        [DayOfWeek.Tuesday] = "tue",
        [DayOfWeek.Wednesday] = "wed",
        [DayOfWeek.Thursday] = "thu",
        [DayOfWeek.Friday] = "fri",
        [DayOfWeek.Saturday] = "sat",
        [DayOfWeek.Sunday] = "sun"
    };

    // Matched exactly, as written in the rule. Only IsAllowed ignores case.
    static readonly HashSet<string> Valid = new(Names.Values);

    public static bool IsValid(string day)
    {
        return Valid.Contains(day);
    }

    // Null means every day. Names are compared without case, so "Mon" and "mon" are the same day.
    public static bool IsAllowed(List<string>? days, DayOfWeek day)
    {
        if (days is null)
        {
            return true;
        }

        var name = Names[day];
        return days.Any(item => string.Equals(item, name, StringComparison.OrdinalIgnoreCase));
    }
}
