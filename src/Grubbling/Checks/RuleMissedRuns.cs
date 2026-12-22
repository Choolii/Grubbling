using Grubbling.Rules;

namespace Grubbling.Checks;

// Works out which time rules should have run in a span of local time. Pure: no clock, no I/O.
public static class RuleMissedRuns
{
    // A rule that has not run this long after its trigger time has missed it. Home Assistant runs the automation at the
    // trigger time, so five minutes is plenty for a late event to arrive.
    public static readonly TimeSpan MissedAfter = TimeSpan.FromMinutes(5);

    // The trigger times, on days the rule runs, whose deadline falls in (fromLocal, toLocal]. The deadline is the trigger
    // time plus MissedAfter. Each deadline falls in one span only, because the spans of the executor tick do not overlap.
    public static List<DateTime> TriggerTimesWhoseDeadlineFellIn(RuleTrigger trigger, DateTime fromLocal, DateTime toLocal)
    {
        var found = new List<DateTime>();
        var at = ScheduleChecks.ParseClock(trigger.At);
        if (at is null || toLocal <= fromLocal)
        {
            return found;
        }

        // A deadline one day either side of the span can be inside it, so the days from a day before to the last day are looked at.
        var firstDay = (fromLocal - MissedAfter).Date;
        var lastDay = (toLocal - MissedAfter).Date;
        for (var day = firstDay; day <= lastDay; day = day.AddDays(1))
        {
            var triggerTime = day + at.Value.ToTimeSpan();
            var deadline = triggerTime + MissedAfter;
            if (deadline > fromLocal && deadline <= toLocal && Weekdays.IsAllowed(trigger.Days, day.DayOfWeek))
            {
                found.Add(triggerTime);
            }
        }

        return found;
    }
}
