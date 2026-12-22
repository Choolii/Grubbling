using System.Collections.Concurrent;
using Grubbling.Executor;
using Grubbling.Reviews;

namespace Grubbling.Agents;

// Puts one agent on the queue when it may run now: it is active, it is not already waiting or running, and it has runs left
// for the day. The schedule and the events both start agents through here, so they keep the same limits.
// A singleton: the queue and the day's notices are shared, and the notices are read from more than one pass.
public sealed class AgentStarter(AgentRunStore runs, AgentQueue queue, ActionLog log, TimeProvider timeProvider)
{
    // The day a "did not run" line was last written for each agent. The line is written once a day, not at every start.
    // It is kept in memory, so after a restart the line can be written once more on the same day.
    readonly ConcurrentDictionary<string, DateOnly> capNoticedOn = new();

    // True when the run was queued. A start that is refused is not logged, except the line about the day's limit.
    public async Task<bool> StartAsync(Agent agent, string trigger, TimeZoneInfo zone, CancellationToken ct)
    {
        if (agent.Status != AgentStatus.Active || queue.IsBusy(agent.Id))
        {
            return false;
        }

        var localNow = TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), zone);
        var today = DateOnly.FromDateTime(localNow.DateTime);

        var startedToday = await RunsTodayAsync(agent.Id, today, zone, ct);
        if (startedToday >= agent.MaxRunsPerDay)
        {
            await NoticeCapAsync(agent, today, localNow, ct);
            return false;
        }

        // Reserved only now, so a failure above never leaves the agent reserved. The worker releases it when the run ends.
        if (!queue.TryReserve(agent.Id))
        {
            return false;
        }

        queue.Enqueue(new AgentQueueItem(agent.Id, trigger));
        return true;
    }

    // Test runs, chat runs and looks back are not counted. Only the runs that were started by a schedule or an event are.
    async Task<int> RunsTodayAsync(string agentId, DateOnly today, TimeZoneInfo zone, CancellationToken ct)
    {
        var all = await runs.ListAsync(agentId, ct);
        return all.Count(run => !run.TestRun && !AgentChatRuns.IsChat(run.Trigger) && !SelfReview.IsReview(run.Trigger) && ReviewClock.LocalDay(run.StartedUtc, zone) == today);
    }

    async Task NoticeCapAsync(Agent agent, DateOnly today, DateTimeOffset localNow, CancellationToken ct)
    {
        if (capNoticedOn.GetValueOrDefault(agent.Id) == today)
        {
            return;
        }

        capNoticedOn[agent.Id] = today;
        await log.AddAsync(new LogEntry
        {
            TimeUtc = timeProvider.GetUtcNow(),
            Kind = LogKinds.Skipped,
            Message = $"{agent.Name} did not run at {localNow:HH:mm}: it has reached its {agent.MaxRunsPerDay} runs for today."
        }, ct);
    }
}
