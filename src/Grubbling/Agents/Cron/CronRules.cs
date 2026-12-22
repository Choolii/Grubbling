using System.Diagnostics.CodeAnalysis;
using Cronos;

namespace Grubbling.Agents;

// The checks a cron expression must pass. Pure: the caller gives the home's zone and the time now, so the tests use fixed
// times. The first problem is a plain sentence, or null when the expression is fine.
public static class CronRules
{
    // The cap looks at the busiest local day of the next month, so a weekday schedule saved on a Saturday is still
    // counted, and so is one that runs only on the first of the month.
    static readonly TimeSpan CapWindow = TimeSpan.FromDays(31);

    // An expression that does not run within this long is said to never run.
    static readonly TimeSpan NeverRunsAfter = TimeSpan.FromDays(366);

    // Null maxRunsPerDay means no cap. The AI's answer is checked that way: the cap is shown to the user, not refused,
    // because the user may raise the agent's limit.
    public static string? FindProblem(string? expression, int? maxRunsPerDay, TimeZoneInfo zone, DateTimeOffset nowUtc)
    {
        if (string.IsNullOrWhiteSpace(expression))
        {
            return null;
        }

        if (!TryParse(expression, out var parsed, out var parseProblem))
        {
            return parseProblem;
        }

        var perDay = CountPerDay(parsed, zone, nowUtc);
        if (maxRunsPerDay is int limit && perDay > limit)
        {
            return $"This runs {perDay} times a day, more than the agent's limit of {limit}. Raise the limit or pick a sparser schedule.";
        }

        if (!RunsWithin(parsed, zone, nowUtc))
        {
            return "This never runs.";
        }

        return null;
    }

    // Standard has five fields and allows L, W and #. A seconds field is refused here, because the planner looks once a minute.
    public static bool TryParse(string expression, [NotNullWhen(true)] out CronExpression? parsed, out string problem)
    {
        try
        {
            parsed = CronExpression.Parse(expression.Trim(), CronFormat.Standard);
            problem = string.Empty;
            return true;
        }
        catch (CronFormatException ex)
        {
            parsed = null;
            problem = $"This is not a cron expression: {ex.Message}";
            return false;
        }
    }

    // The runs on the busiest local day from now and a month on. The agent's daily limit counts local days too.
    public static int CountPerDay(CronExpression expression, TimeZoneInfo zone, DateTimeOffset nowUtc)
    {
        var runs = expression.GetOccurrences(nowUtc, nowUtc.Add(CapWindow), zone, fromInclusive: true, toInclusive: false);
        var perDay = runs
            .GroupBy(run => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(run, zone).DateTime))
            .Select(day => day.Count())
            .ToList();

        return perDay.Count == 0 ? 0 : perDay.Max();
    }

    static bool RunsWithin(CronExpression expression, TimeZoneInfo zone, DateTimeOffset nowUtc)
    {
        var next = expression.GetNextOccurrence(nowUtc, zone);
        return next is { } at && at <= nowUtc.Add(NeverRunsAfter);
    }
}

// The home's zone and the time now, which the cron checks count with. The caller reads the zone from the home.
public sealed record CronClock(TimeZoneInfo Zone, DateTimeOffset NowUtc);
