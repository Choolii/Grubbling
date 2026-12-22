using Grubbling.Planner;

namespace Grubbling.Agents;

// Finds the agents whose time has come and starts them through the starter, which puts them on the queue. It does not run
// them: a run may take two minutes, and the planner pass must not wait for it. The worker takes the queue one run at a time.
// A time that passed while Grubbling was stopped is not made up. Only the current minute is looked at, and the few minutes
// before it when a pass came late (see CatchUpMinutes).
public sealed class AgentScheduler(
    AgentStore agents,
    AgentStarter starter,
    AgentEventWatcher events,
    NewPricesWatch newPrices,
    AgentActionStore actions,
    AgentRunStore runs,
    AgentQueue queue,
    TimeProvider timeProvider)
{
    // A pass can come late, because the planner does other work first, and then a minute is never looked at. A cron time in
    // the minutes just before this pass is still run. Longer ago than this, the time is left, the same as after a stop.
    const int CatchUpMinutes = 5;

    // The minute of the last pass that looked at the schedule. Null before the first pass.
    DateTimeOffset? lastMinute;

    // Called on every planner pass. The waiting requests that ran out of time are marked first, so nothing runs after its time.
    // The new prices are looked at next, and the events after them, so an agent whose event came in is not also started by its time.
    // An agent that already waits or runs is skipped, so two passes in one minute start one run.
    public async Task RunDueAsync(TimeZoneInfo zone, PriceList? prices, CancellationToken ct)
    {
        await actions.ExpireDueAsync(ct);
        newPrices.Check(prices, zone);
        await events.RunDueAsync(zone, ct);

        var nowUtc = timeProvider.GetUtcNow();
        var thisMinute = CronDue.StartOfMinute(nowUtc);

        // A second pass in the same minute would start a quick run twice, so the times are looked at once a minute.
        if (lastMinute is { } seen && thisMinute <= seen)
        {
            return;
        }

        var lookedAt = LookedAt(thisMinute);
        lastMinute = thisMinute;

        var localNow = TimeZoneInfo.ConvertTime(nowUtc, zone);
        var all = await agents.ListAsync(ct);
        foreach (var agent in all)
        {
            if (AgentDue.IsDue(agent, nowUtc, zone, lookedAt))
            {
                await starter.StartAsync(agent, $"Scheduled {localNow:HH:mm}", zone, ct);
            }
        }

        if (localNow.Hour == SelfReview.Hour && localNow.Minute == 0)
        {
            await QueueReviewsAsync(all, nowUtc, ct);
        }
    }

    // A look back goes past the starter, since it does not count against the runs for the day. An agent that is busy
    // now is looked at again the next night.
    async Task QueueReviewsAsync(List<Agent> all, DateTimeOffset nowUtc, CancellationToken ct)
    {
        foreach (var agent in all)
        {
            if (agent.Status != AgentStatus.Active)
            {
                continue;
            }

            var agentRuns = await runs.ListAsync(agent.Id, ct);
            if (!SelfReview.IsDue(agentRuns, nowUtc) || !queue.TryReserve(agent.Id))
            {
                continue;
            }

            queue.Enqueue(new AgentQueueItem(agent.Id, SelfReview.Trigger));
        }
    }

    // The minute after which the cron is looked at: the last pass's minute, but no further back than the catch-up.
    DateTimeOffset LookedAt(DateTimeOffset thisMinute)
    {
        var oldest = thisMinute.AddMinutes(-CatchUpMinutes);
        if (lastMinute is not { } last || last < oldest)
        {
            return thisMinute.AddMinutes(-1);
        }

        return last;
    }
}
