using System.Globalization;

namespace Grubbling.Agents;

// What the form shows under a cron expression: the next few run times, and how many runs a day it makes.
// Pure apart from the clock and the zone, which the caller gives.
public static class CronPreview
{
    public const int ShownRuns = 5;

    // How far ahead the next runs are looked for. A run further away than this is not shown.
    static readonly TimeSpan Horizon = TimeSpan.FromDays(366);

    public static CronPreviewView Of(string? expression, TimeZoneInfo zone, DateTimeOffset nowUtc)
    {
        if (string.IsNullOrWhiteSpace(expression))
        {
            return Refused("Write a cron expression, such as 0 7 * * *.");
        }

        if (!CronRules.TryParse(expression, out var parsed, out var parseProblem))
        {
            return Refused(parseProblem);
        }

        // The cap is not checked here. The page shows the count, and the agent's limit is its own check.
        var problem = CronRules.FindProblem(expression, null, zone, nowUtc);
        if (problem is not null)
        {
            return Refused(problem);
        }

        var runs = parsed
            .GetOccurrences(nowUtc, nowUtc.Add(Horizon), zone, fromInclusive: false, toInclusive: false)
            .Take(ShownRuns)
            .Select(run => new CronRunView(LocalText(run, zone), RunWords(run, nowUtc, zone)))
            .ToList();

        return new CronPreviewView(true, null, runs, CronRules.CountPerDay(parsed, zone, nowUtc));
    }

    // "2026-11-06 07:00" in the home's zone, the same format the run log uses.
    public static string LocalText(DateTimeOffset utc, TimeZoneInfo zone)
    {
        return TimeZoneInfo.ConvertTime(utc, zone).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
    }

    // "today 14:15", "tomorrow 06:00", or the day and the date for anything later, such as "Wed 18 Nov 08:00".
    public static string RunWords(DateTimeOffset utc, DateTimeOffset nowUtc, TimeZoneInfo zone)
    {
        var local = TimeZoneInfo.ConvertTime(utc, zone);
        var today = TimeZoneInfo.ConvertTime(nowUtc, zone).Date;
        var clock = local.ToString("HH:mm", CultureInfo.InvariantCulture);

        if (local.Date == today)
        {
            return $"today {clock}";
        }

        if (local.Date == today.AddDays(1))
        {
            return $"tomorrow {clock}";
        }

        return local.ToString("ddd d MMM HH:mm", CultureInfo.InvariantCulture);
    }

    static CronPreviewView Refused(string problem)
    {
        return new CronPreviewView(false, problem, [], 0);
    }
}

// One run time: the local time as "2026-11-06 07:00", and the same time in words, such as "tomorrow 07:00".
public sealed record CronRunView(string Local, string Words);

// The preview as the page reads it. When ok is false, problem says why and the runs are empty.
public sealed record CronPreviewView(bool Ok, string? Problem, List<CronRunView> NextRuns, int PerDay);
