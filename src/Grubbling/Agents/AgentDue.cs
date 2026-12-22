using Grubbling.Rules;

namespace Grubbling.Agents;

// Whether an agent is due at this minute: one of its times on one of its days, or its cron expression at this minute.
// Pure, so the scheduler and its tests use the same check.
public static class AgentDue
{
    // A paused agent is never due. An active one is due when a row or the cron names this minute.
    // lastLookedAtUtc is the minute of the pass before this one. Only the cron uses it, to catch a minute that was skipped.
    public static bool IsDue(Agent agent, DateTimeOffset nowUtc, TimeZoneInfo zone, DateTimeOffset? lastLookedAtUtc = null)
    {
        if (agent.Status != AgentStatus.Active)
        {
            return false;
        }

        var localNow = TimeZoneInfo.ConvertTime(nowUtc, zone).DateTime;
        return IsRowDue(agent.Schedule, localNow) || CronDue.IsDue(agent.Cron, nowUtc, zone, lastLookedAtUtc);
    }

    // The rows alone. AgentNextRun reads the rows the same way, so both agree on what a row means.
    public static bool IsRowDue(List<AgentSchedule> schedule, DateTime localNow)
    {
        return schedule.Any(entry => IsEntryDue(entry, localNow));
    }

    // Only the hour and the minute count. The planner looks once a minute, so the seconds are never the point.
    static bool IsEntryDue(AgentSchedule entry, DateTime localNow)
    {
        var clock = ScheduleChecks.ParseClock(entry.At);
        if (clock is null)
        {
            return false;
        }

        return clock.Value.Hour == localNow.Hour
            && clock.Value.Minute == localNow.Minute
            && Weekdays.IsAllowed(entry.Days, localNow.DayOfWeek);
    }
}
