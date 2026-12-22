using Grubbling.Rules;

namespace Grubbling.Agents;

// When an agent runs next by itself: the earlier of its next row time and its next cron run. Null when it runs only when
// asked, or when it is paused, the same as AgentDue. The list and the page show it.
public static class AgentNextRun
{
    // Eight days reach every weekday at every time, so the rows are looked at this far ahead.
    const int LookAheadMinutes = 8 * 24 * 60;

    public static DateTimeOffset? Of(Agent agent, DateTimeOffset nowUtc, TimeZoneInfo zone)
    {
        if (agent.Status != AgentStatus.Active)
        {
            return null;
        }

        var rowsNext = RowsNext(agent.Schedule, nowUtc, zone);
        var cronNext = CronDue.Next(agent.Cron, nowUtc, zone);

        if (rowsNext is null)
        {
            return cronNext;
        }

        if (cronNext is null)
        {
            return rowsNext;
        }

        return rowsNext <= cronNext ? rowsNext : cronNext;
    }

    // The first minute after now that a row names. The minutes are walked, so a time that is skipped by a change of
    // daylight saving time is never returned.
    static DateTimeOffset? RowsNext(List<AgentSchedule> schedule, DateTimeOffset nowUtc, TimeZoneInfo zone)
    {
        if (schedule.Count == 0)
        {
            return null;
        }

        var start = CronDue.StartOfMinute(nowUtc);
        for (var minute = 1; minute <= LookAheadMinutes; minute++)
        {
            var candidate = start.AddMinutes(minute);
            var localCandidate = TimeZoneInfo.ConvertTime(candidate, zone).DateTime;
            if (AgentDue.IsRowDue(schedule, localCandidate))
            {
                return candidate;
            }
        }

        return null;
    }
}
