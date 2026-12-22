using Grubbling.Reviews;

namespace Grubbling.Timeline;

// Turns what is stored for one local day into the timeline's events. Pure: the caller passes in the records and the names.
// Every event is kept here. Repeats are folded on the page only, so the text and the AI see each one.
public static class TimelineBuilder
{
    public static List<TimelineEvent> Build(DateOnly day, TimeZoneInfo zone, TimelineSources sources)
    {
        var events = new List<TimelineEvent>();
        events.AddRange(TimelineLogEvents.From(
            sources.Entries.Where(entry => IsOnDay(entry.TimeUtc, day, zone)), zone, sources.DeviceNames));

        events.AddRange(TimelineGoalEvents.From(
            sources.Checks.Where(check => IsOnDay(check.DeadlineUtc, day, zone)), zone, sources.DeviceNames));

        events.AddRange(TimelineRuleEvents.From(
            sources.Runs.Where(run => IsOnDay(run.FiredUtc, day, zone)), sources.Instructions, zone, sources.DeviceNames));

        events.AddRange(TimelineDeviceEvents.From(
            sources.Switches.Where(item => IsOnDay(item.TimeUtc, day, zone)), sources.Instructions, sources.DeviceNames));

        events.AddRange(TimelineAgentEvents.From(
            sources.AgentRuns.Where(run => IsOnDay(run.FinishedUtc, day, zone))));

        events.AddRange(TimelineAdjustmentEvents.From(
            sources.AdjustmentChecks.Where(check => IsOnDay(check.EndedUtc, day, zone)),
            sources.Instructions, zone, sources.DeviceNames));

        if (sources.Review is { } review && review.Day == day)
        {
            events.Add(TimelineReviewEvents.Of(review, zone));
        }

        return events.OrderBy(item => item.TimeUtc).ToList();
    }

    // A moment belongs to the local day it falls on in the home's zone, the same day the reviews use.
    public static bool IsOnDay(DateTimeOffset utc, DateOnly day, TimeZoneInfo zone)
    {
        return ReviewClock.LocalDay(utc, zone) == day;
    }
}
