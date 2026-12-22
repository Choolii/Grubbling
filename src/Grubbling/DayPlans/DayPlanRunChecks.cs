namespace Grubbling.DayPlans;

// Checks one run of a device that runs in turns (see AdjustmentRuns): it is not longer than its limit, and it keeps the
// rest from the device's other runs. A run may use the cheap limit only when the whole run lies in one stretch the plan
// itself calls cheap. The AI picks the cheap hours, code holds it to them. Pure.
public static class DayPlanRunChecks
{
    public static RunCheck Check(AdjustmentFacts adjustment, DateTimeOffset start, DateTimeOffset end, List<DayPlanStep> kept, List<DayPlanPeriod> periods)
    {
        var runs = adjustment.Runs!;
        var cheap = IsInsideCheap(start, end, periods);
        var limit = cheap && runs.CheapMaxMinutes is { } longer ? longer : runs.MaxMinutes;

        var minutes = (int)Math.Ceiling((end - start).TotalMinutes);
        if (minutes > limit)
        {
            return new RunCheck(LimitProblem(minutes, runs, cheap), false);
        }

        if (IsTooClose(adjustment.EntityId, start, end, kept, runs.RestMinutes))
        {
            return new RunCheck($"It starts less than {runs.RestMinutes} minutes from another run, so the two would be one long run.", false);
        }

        return new RunCheck(null, cheap);
    }

    static string LimitProblem(int minutes, RunFacts runs, bool cheap)
    {
        if (cheap || runs.CheapMaxMinutes is null)
        {
            var limit = cheap ? runs.CheapMaxMinutes ?? runs.MaxMinutes : runs.MaxMinutes;
            return $"A run of {minutes} minutes is longer than the {limit} allowed.";
        }

        return $"A run of {minutes} minutes is longer than the {runs.MaxMinutes} allowed outside a cheap stretch.";
    }

    static bool IsInsideCheap(DateTimeOffset start, DateTimeOffset end, List<DayPlanPeriod> periods)
    {
        return periods.Any(period =>
            period.Kind == DayPlanKinds.Cheap && period.StartUtc <= start && end <= period.EndUtc);
    }

    static bool IsTooClose(string entityId, DateTimeOffset start, DateTimeOffset end, List<DayPlanStep> kept, int restMinutes)
    {
        var rest = TimeSpan.FromMinutes(restMinutes);
        return kept.Any(other =>
            other.EntityId == entityId
            && start < other.EndUtc + rest
            && end + rest > other.StartUtc);
    }
}

// Problem is null when the run is kept. Cheap says it may use the cheap limit.
public sealed record RunCheck(string? Problem, bool Cheap);
