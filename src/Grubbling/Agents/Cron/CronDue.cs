using Cronos;

namespace Grubbling.Agents;

// Whether a cron expression is due at this minute, and when it is next. Pure apart from the clock it is given.
public static class CronDue
{
    // The planner looks once a minute. A minute is due when the next occurrence after the last minute that was looked at is
    // this minute or earlier. Normally that is the minute before, so each occurrence is found once. When a pass came late and
    // a minute was skipped, the window is longer, so the occurrence in the skipped minute is not lost.
    // Several occurrences in one window start one run, because the caller starts the agent once.
    public static bool IsDue(string? expression, DateTimeOffset nowUtc, TimeZoneInfo zone, DateTimeOffset? lastLookedAtUtc = null)
    {
        var parsed = Parsed(expression);
        if (parsed is null)
        {
            return false;
        }

        var thisMinute = StartOfMinute(nowUtc);
        var after = lastLookedAtUtc is { } last ? StartOfMinute(last) : thisMinute.AddMinutes(-1);
        var next = parsed.GetNextOccurrence(after, zone);

        return next is { } at && at <= thisMinute;
    }

    public static DateTimeOffset? Next(string? expression, DateTimeOffset nowUtc, TimeZoneInfo zone)
    {
        var parsed = Parsed(expression);
        return parsed?.GetNextOccurrence(nowUtc, zone);
    }

    // The expressions are checked when an agent is saved, so one that does not parse is never due. It is not shown as a problem here.
    static CronExpression? Parsed(string? expression)
    {
        if (string.IsNullOrWhiteSpace(expression))
        {
            return null;
        }

        return CronRules.TryParse(expression, out var parsed, out _) ? parsed : null;
    }

    public static DateTimeOffset StartOfMinute(DateTimeOffset time)
    {
        var utc = time.ToUniversalTime();
        return new DateTimeOffset(utc.Year, utc.Month, utc.Day, utc.Hour, utc.Minute, 0, TimeSpan.Zero);
    }
}
