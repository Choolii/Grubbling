using Grubbling.HomeAssistant;
using Grubbling.HomeModel;

namespace Grubbling.Agents;

// Starts agents when something they listen for happens: a device changes, a Home Assistant automation runs, or Grubbling
// publishes one of its own events. The minute pass (see AgentScheduler) finishes the waits and reads the publishes.
// A singleton: it remembers the waits, the last starts and the outage count between changes. The executor and the planner
// both call it, so every call takes one lock. It keeps its own copy of the agents, so a state change never reads the file.
public sealed class AgentEventWatcher(
    AgentStore agents,
    AgentStarter starter,
    AgentEvents publishes,
    AgentEventWaits waits,
    ZoneMemory zones,
    TimeProvider timeProvider)
{
    // The same event of the same agent does not start it again within this time. A device that flutters starts one run, not many.
    public static readonly TimeSpan FlutterWindow = TimeSpan.FromMinutes(15);

    const string Unavailable = "unavailable";

    readonly SemaphoreSlim gate = new(1, 1);

    readonly OutageCounter outage = new();

    // The last time each event started its agent, found by the agent and the event's key. The flutter guard reads it.
    readonly Dictionary<(string AgentId, string Key), DateTimeOffset> lastStarts = [];

    // The agents as of the store's version. Every state change of the home comes here, so the file is read again only after a save.
    List<Agent> current = [];

    int seenVersion = -1;

    // A device changed. Called by the executor after the state cache has the new state.
    public Task OnStateChangeAsync(StateChange change, CancellationToken ct)
    {
        return WithLockAsync(() => WatchStateAsync(change, ct), ct);
    }

    // Home Assistant ran an automation, whether Grubbling wrote it or not.
    public Task OnAutomationFiredAsync(AutomationFired fired, CancellationToken ct)
    {
        return WithLockAsync(() => WatchAutomationAsync(fired, ct), ct);
    }

    // Called once a minute, before the schedule. It starts the agents whose wait is over, and the agents with a Grubbling
    // event that was published since the last minute.
    public Task RunDueAsync(TimeZoneInfo zone, CancellationToken ct)
    {
        return WithLockAsync(() => FinishPassAsync(zone, ct), ct);
    }

    async Task WithLockAsync(Func<Task> work, CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            await work();
        }
        finally
        {
            gate.Release();
        }
    }

    // Callers hold the gate. The version is read before the file, so a save in between is seen on the next call.
    async Task<List<Agent>> AgentsAsync(CancellationToken ct)
    {
        var version = agents.Version;
        if (version != seenVersion)
        {
            current = await agents.ListAsync(ct);
            seenVersion = version;
        }

        return current;
    }

    async Task WatchStateAsync(StateChange change, CancellationToken ct)
    {
        var now = timeProvider.GetUtcNow();
        NoteOutage(change, now);

        var zone = zones.Zone;
        if (zone is null)
        {
            return;
        }

        foreach (var agent in await AgentsAsync(ct))
        {
            foreach (var ev in agent.Events)
            {
                if (ev.Kind == AgentEventKinds.State && ev.EntityId == change.EntityId)
                {
                    await WatchStateEventAsync(agent, ev, change, zone, now, ct);
                }
            }
        }
    }

    // Counts a device that became unavailable. The count is kept for the whole home, whether an agent listens or not.
    void NoteOutage(StateChange change, DateTimeOffset now)
    {
        var became = change.NewState?.State == Unavailable && change.OldState?.State != Unavailable;
        if (!became)
        {
            return;
        }

        if (outage.NoteChange(change.EntityId, now) is { } count)
        {
            publishes.Publish(GrubblingEventKinds.Outage, $"{count} entities became unavailable within {OutageCounter.WindowMinutes} minutes.");
        }
    }

    async Task WatchStateEventAsync(
        Agent agent,
        AgentEvent ev,
        StateChange change,
        TimeZoneInfo zone,
        DateTimeOffset now,
        CancellationToken ct)
    {
        if (ev.ForMinutes is not { } minutes)
        {
            if (AgentEventMatch.Crosses(ev, change))
            {
                await StartAsync(agent, ev, AgentEventWords.StateTrigger(ev, change.NewState!, change.OldState), zone, now, ct);
            }

            return;
        }

        // A wait is kept only while its state holds. A change that breaks the state forgets the wait, so only a held state starts it.
        if (!AgentEventMatch.Holds(ev, change.NewState))
        {
            waits.Forget(agent.Id, ev);
            return;
        }

        if (AgentEventMatch.Crosses(ev, change))
        {
            var trigger = AgentEventWords.WaitTrigger(ev, change.NewState!, minutes);
            waits.Start(agent.Id, ev, now, minutes, trigger);
        }
    }

    async Task WatchAutomationAsync(AutomationFired fired, CancellationToken ct)
    {
        var zone = zones.Zone;
        if (zone is null)
        {
            return;
        }

        var now = timeProvider.GetUtcNow();
        var trigger = AgentEventWords.AutomationTrigger(fired.EntityId);
        foreach (var agent in await AgentsAsync(ct))
        {
            foreach (var ev in agent.Events)
            {
                if (ev.Kind == AgentEventKinds.Automation && ev.EntityId == fired.EntityId)
                {
                    await StartAsync(agent, ev, trigger, zone, now, ct);
                }
            }
        }
    }

    async Task FinishPassAsync(TimeZoneInfo zone, CancellationToken ct)
    {
        var now = timeProvider.GetUtcNow();
        var all = await AgentsAsync(ct);

        foreach (var published in publishes.Take())
        {
            await StartForPublishAsync(all, published, zone, now, ct);
        }

        foreach (var wait in waits.TakeDue(now))
        {
            await StartWaitedAsync(all, wait, zone, now, ct);
        }
    }

    // The agent may have been deleted, or the event edited, while it waited. Then there is nothing to start.
    async Task StartWaitedAsync(List<Agent> all, AgentEventWaits.Wait wait, TimeZoneInfo zone, DateTimeOffset now, CancellationToken ct)
    {
        var agent = all.FirstOrDefault(item => item.Id == wait.AgentId);
        var ev = agent?.Events.FirstOrDefault(item => item.KeyText() == wait.Key);
        if (agent is not null && ev is not null)
        {
            await StartAsync(agent, ev, wait.Trigger, zone, now, ct);
        }
    }

    async Task StartForPublishAsync(List<Agent> all, PublishedEvent published, TimeZoneInfo zone, DateTimeOffset now, CancellationToken ct)
    {
        var trigger = AgentEventWords.GrubblingTrigger(published);
        foreach (var agent in all)
        {
            foreach (var ev in agent.Events)
            {
                if (ListensFor(agent, ev, published))
                {
                    await StartAsync(agent, ev, trigger, zone, now, ct);
                }
            }
        }
    }

    // A Grubbling event listens for its own kind. An "another agent finished" event listens only for the agent it names,
    // and an agent never starts itself, even if its own finished run is the one published.
    static bool ListensFor(Agent agent, AgentEvent ev, PublishedEvent published)
    {
        if (ev.Kind != AgentEventKinds.Grubbling || ev.Event != published.Kind)
        {
            return false;
        }

        if (published.Kind != GrubblingEventKinds.AgentDone)
        {
            return true;
        }

        return published.AgentId is not null && ev.AgentId == published.AgentId && agent.Id != published.AgentId;
    }

    // Starts the agent for one event, unless the same event started it within the flutter window. Only a start that is
    // queued counts, so a start that was refused, for example because the agent is busy, does not hold back the next one.
    async Task StartAsync(Agent agent, AgentEvent ev, string trigger, TimeZoneInfo zone, DateTimeOffset now, CancellationToken ct)
    {
        var key = (agent.Id, ev.KeyText());
        if (lastStarts.TryGetValue(key, out var last) && now - last < FlutterWindow)
        {
            return;
        }

        if (await starter.StartAsync(agent, trigger, zone, ct))
        {
            lastStarts[key] = now;
        }
    }
}
