using Grubbling.Agents;
using Grubbling.Executor;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Agents;

// The events through the real app: the executor sees the device change, the minute pass finishes the waits and the publishes,
// and the queue shows which agent was started and why.
public sealed class AgentEventWatcherTests
{
    const string Sauna = "climate.sauna";

    const string Door = "binary_sensor.ytterdorr";

    static readonly TimeSpan Flutter = TimeSpan.FromMinutes(15);

    [Fact]
    public async Task AStateChange_QueuesTheAgent_WithTheReasonInItsTrigger()
    {
        await using var rig = await RigAsync();
        var agent = await SaveAsync(rig, Watching(State(Sauna, to: "heat")));

        await Executor(rig).HandleChangeAsync(Change(Sauna, "off", "heat", "Sauna"));

        var item = await rig.Get<AgentQueue>().NextAsync(CancellationToken.None);
        Assert.Equal(agent.Id, item.AgentId);
        Assert.Equal("Event: Sauna changed from off to heat", item.Trigger);
    }

    [Fact]
    public async Task APausedAgent_IsNotQueued()
    {
        await using var rig = await RigAsync();
        var agent = Watching(State(Sauna, to: "heat"));
        agent.Status = AgentStatus.Paused;
        await SaveAsync(rig, agent);

        await Executor(rig).HandleChangeAsync(Change(Sauna, "off", "heat", "Sauna"));

        Assert.Equal(0, rig.Get<AgentQueue>().Waiting);
    }

    [Fact]
    public async Task AChangeThatDoesNotCross_IsNotQueued()
    {
        await using var rig = await RigAsync();
        await SaveAsync(rig, Watching(State(Sauna, to: "heat")));

        await Executor(rig).HandleChangeAsync(Change(Sauna, "heat", "heat", "Sauna"));

        Assert.Equal(0, rig.Get<AgentQueue>().Waiting);
    }

    [Fact]
    public async Task TheSameEvent_WithinFifteenMinutes_StartsTheAgentOnce()
    {
        await using var rig = await RigAsync();
        await SaveAsync(rig, Watching(State(Sauna, to: "heat")));
        var queue = rig.Get<AgentQueue>();

        await HeatAsync(rig);
        await FreeAsync(rig);

        rig.Time.Now = rig.Time.Now.AddMinutes(5);
        await HeatAsync(rig);

        Assert.Equal(0, queue.Waiting);
    }

    [Fact]
    public async Task TheSameEvent_AfterFifteenMinutes_StartsTheAgentAgain()
    {
        await using var rig = await RigAsync();
        await SaveAsync(rig, Watching(State(Sauna, to: "heat")));

        await HeatAsync(rig);
        await FreeAsync(rig);

        rig.Time.Now = rig.Time.Now.Add(Flutter).AddMinutes(1);
        await HeatAsync(rig);

        Assert.Equal(1, rig.Get<AgentQueue>().Waiting);
    }

    [Fact]
    public async Task AStateHeldForItsMinutes_StartsOnce_WithTheWaitInItsTrigger()
    {
        await using var rig = await RigAsync();
        var agent = await SaveAsync(rig, Watching(State(Door, to: "on", forMinutes: 10)));
        await Executor(rig).HandleChangeAsync(Change(Door, "off", "on", "Ytterdörr"));

        rig.Time.Now = rig.Time.Now.AddMinutes(10);
        await rig.Get<AgentScheduler>().RunDueAsync(AgentRig.Zone, null, CancellationToken.None);

        var item = await rig.Get<AgentQueue>().NextAsync(CancellationToken.None);
        Assert.Equal(agent.Id, item.AgentId);
        Assert.Equal("Event: Ytterdörr has been on for 10 minutes", item.Trigger);
        await FreeAsync(rig);

        await rig.Get<AgentScheduler>().RunDueAsync(AgentRig.Zone, null, CancellationToken.None);
        Assert.Equal(0, rig.Get<AgentQueue>().Waiting);
    }

    // A door that is shut again before the time is over is not reported. Only a state that holds starts the agent.
    [Fact]
    public async Task AStateBrokenBeforeItsMinutes_StartsNothing()
    {
        await using var rig = await RigAsync();
        await SaveAsync(rig, Watching(State(Door, to: "on", forMinutes: 10)));
        await Executor(rig).HandleChangeAsync(Change(Door, "off", "on", "Ytterdörr"));

        rig.Time.Now = rig.Time.Now.AddMinutes(5);
        await Executor(rig).HandleChangeAsync(Change(Door, "on", "off", "Ytterdörr"));

        rig.Time.Now = rig.Time.Now.AddMinutes(5);
        await rig.Get<AgentScheduler>().RunDueAsync(AgentRig.Zone, null, CancellationToken.None);

        Assert.Equal(0, rig.Get<AgentQueue>().Waiting);
    }

    // The watcher keeps its own copy of the agents, so a save must reach it: a new agent, a pause and a deleted agent.
    [Fact]
    public async Task AnAgentSavedAfterAChange_IsSeenOnTheNextChange()
    {
        await using var rig = await RigAsync();
        await Executor(rig).HandleChangeAsync(Change(Sauna, "heat", "off", "Sauna"));
        var agent = await SaveAsync(rig, Watching(State(Sauna, to: "heat")));

        await Executor(rig).HandleChangeAsync(Change(Sauna, "off", "heat", "Sauna"));
        var item = await rig.Get<AgentQueue>().NextAsync(CancellationToken.None);
        Assert.Equal(agent.Id, item.AgentId);
        await FreeAsync(rig);

        agent.Status = AgentStatus.Paused;
        await SaveAsync(rig, agent);
        rig.Time.Now = rig.Time.Now.Add(Flutter).AddMinutes(1);
        await HeatAsync(rig);

        Assert.Equal(0, rig.Get<AgentQueue>().Waiting);
    }

    // The list of events is edited while the door has been open for a while. The wait belongs to the event it was made for,
    // so it must not start the agent for a different event that now stands in the same place.
    [Fact]
    public async Task AWait_DoesNotStartTheAgent_WhenItsEventWasEdited()
    {
        await using var rig = await RigAsync();
        var agent = await SaveAsync(rig, Watching(State(Door, to: "on", forMinutes: 10)));
        await Executor(rig).HandleChangeAsync(Change(Door, "off", "on", "Ytterdörr"));

        agent.Events = [State(Door, to: "on", forMinutes: 30)];
        await SaveAsync(rig, agent);
        rig.Time.Now = rig.Time.Now.AddMinutes(10);
        await rig.Get<AgentScheduler>().RunDueAsync(AgentRig.Zone, null, CancellationToken.None);

        Assert.Equal(0, rig.Get<AgentQueue>().Waiting);
    }

    [Fact]
    public async Task AWait_StillStarts_WhenAnotherEventWasAddedBeforeIt()
    {
        await using var rig = await RigAsync();
        var agent = await SaveAsync(rig, Watching(State(Door, to: "on", forMinutes: 10)));
        await Executor(rig).HandleChangeAsync(Change(Door, "off", "on", "Ytterdörr"));

        agent.Events = [Grubbling(GrubblingEventKinds.NewPrices), State(Door, to: "on", forMinutes: 10)];
        await SaveAsync(rig, agent);
        rig.Time.Now = rig.Time.Now.AddMinutes(10);
        await rig.Get<AgentScheduler>().RunDueAsync(AgentRig.Zone, null, CancellationToken.None);

        var item = await rig.Get<AgentQueue>().NextAsync(CancellationToken.None);
        Assert.Equal("Event: Ytterdörr has been on for 10 minutes", item.Trigger);
    }

    [Fact]
    public async Task AWait_OfADeletedAgent_StartsNothing()
    {
        await using var rig = await RigAsync();
        var agent = await SaveAsync(rig, Watching(State(Door, to: "on", forMinutes: 10)));
        await Executor(rig).HandleChangeAsync(Change(Door, "off", "on", "Ytterdörr"));

        await rig.Get<AgentStore>().DeleteAsync(agent.Id);
        rig.Time.Now = rig.Time.Now.AddMinutes(10);
        await rig.Get<AgentScheduler>().RunDueAsync(AgentRig.Zone, null, CancellationToken.None);

        Assert.Equal(0, rig.Get<AgentQueue>().Waiting);
    }

    // The same device flapping is one entity, however often it drops out.
    [Fact]
    public async Task OneDeviceDroppingOutTwentyTimes_IsNotAnOutage()
    {
        await using var rig = await RigAsync();

        for (var index = 0; index < 20; index++)
        {
            await Executor(rig).HandleChangeAsync(Change("sensor.flapping", "on", "unavailable", "Flapping"));
        }

        Assert.Empty(rig.Get<AgentEvents>().Take());
    }

    [Fact]
    public async Task AnAutomationRun_QueuesTheAgent_WhetherOrNotGrubblingWroteIt()
    {
        await using var rig = await RigAsync();
        var agent = await SaveAsync(rig, Watching(new AgentEvent { Kind = AgentEventKinds.Automation, EntityId = "automation.sauna_on" }));

        await Executor(rig).HandleFiringAsync(new AutomationFired("sauna_on", "automation.sauna_on", "ctx-a", "Sauna on"));

        var item = await rig.Get<AgentQueue>().NextAsync(CancellationToken.None);
        Assert.Equal(agent.Id, item.AgentId);
        Assert.Equal("Event: automation automation.sauna_on ran", item.Trigger);
    }

    [Fact]
    public async Task AGrubblingEvent_StartsTheAgentThatListensForIt_OnTheNextMinute()
    {
        await using var rig = await RigAsync();
        var listening = await SaveAsync(rig, Watching(Grubbling(GrubblingEventKinds.LoweringEndedEarly)));
        await SaveAsync(rig, Watching(Grubbling(GrubblingEventKinds.NewPrices)));

        rig.Get<AgentEvents>().Publish(GrubblingEventKinds.LoweringEndedEarly, "Luftvärmepumpen: Ended early: Vardagsrum is 18.5 °C.");
        Assert.Equal(0, rig.Get<AgentQueue>().Waiting);

        await rig.Get<AgentScheduler>().RunDueAsync(AgentRig.Zone, null, CancellationToken.None);

        var item = await rig.Get<AgentQueue>().NextAsync(CancellationToken.None);
        Assert.Equal(listening.Id, item.AgentId);
        Assert.Equal("Event: Grubbling — A lowering ended early: Luftvärmepumpen: Ended early: Vardagsrum is 18.5 °C.", item.Trigger);
        Assert.Equal(0, rig.Get<AgentQueue>().Waiting);
    }

    [Fact]
    public async Task ARunThatWouldPassTheDailyLimit_IsNotStartedByAnEvent()
    {
        await using var rig = await RigAsync();
        var agent = Watching(Grubbling(GrubblingEventKinds.NewPrices));
        agent.MaxRunsPerDay = 1;
        await SaveAsync(rig, agent);
        await rig.Get<AgentRunStore>().SaveAsync(new AgentRun
        {
            AgentId = agent.Id,
            AgentName = agent.Name,
            Trigger = "Scheduled 06:30",
            StartedUtc = rig.Time.Now.AddMinutes(-40),
            FinishedUtc = rig.Time.Now.AddMinutes(-39),
            Status = AgentRunStatus.Done
        });

        rig.Get<AgentEvents>().Publish(GrubblingEventKinds.NewPrices, string.Empty);
        await rig.Get<AgentScheduler>().RunDueAsync(AgentRig.Zone, null, CancellationToken.None);

        Assert.Equal(0, rig.Get<AgentQueue>().Waiting);
    }

    [Fact]
    public async Task AnotherAgentFinished_StartsOnlyTheAgentThatNamesIt()
    {
        await using var rig = await RigAsync();
        var finisher = await SaveAsync(rig, Watching());
        var named = await SaveAsync(rig, Watching(AgentDone(finisher.Id)));
        await SaveAsync(rig, Watching(AgentDone("someone-else")));

        rig.Get<AgentEvents>().Publish(GrubblingEventKinds.AgentDone, finisher.Name, finisher.Id);
        await rig.Get<AgentScheduler>().RunDueAsync(AgentRig.Zone, null, CancellationToken.None);

        var item = await rig.Get<AgentQueue>().NextAsync(CancellationToken.None);
        Assert.Equal(named.Id, item.AgentId);
        Assert.Equal($"Event: Grubbling — Another agent finished a run: {finisher.Name}", item.Trigger);
        Assert.Equal(0, rig.Get<AgentQueue>().Waiting);
    }

    [Fact]
    public async Task AnAgentIsNeverStartedByItsOwnFinishedRun()
    {
        await using var rig = await RigAsync();
        var agent = await SaveAsync(rig, Watching());
        agent.Events = [AgentDone(agent.Id)];
        await SaveAsync(rig, agent);

        rig.Get<AgentEvents>().Publish(GrubblingEventKinds.AgentDone, agent.Name, agent.Id);
        await rig.Get<AgentScheduler>().RunDueAsync(AgentRig.Zone, null, CancellationToken.None);

        Assert.Equal(0, rig.Get<AgentQueue>().Waiting);
    }

    [Fact]
    public async Task TwentyDevicesBecomingUnavailable_PublishOneOutage()
    {
        await using var rig = await RigAsync();
        var executor = Executor(rig);

        for (var index = 0; index < 20; index++)
        {
            await executor.HandleChangeAsync(Change($"sensor.device_{index}", "on", "unavailable", $"Device {index}"));
        }

        var published = Assert.Single(rig.Get<AgentEvents>().Take());
        Assert.Equal(GrubblingEventKinds.Outage, published.Kind);
        Assert.Equal("20 entities became unavailable within 10 minutes.", published.Text);
    }

    [Fact]
    public async Task NineteenDevicesBecomingUnavailable_PublishNothing()
    {
        await using var rig = await RigAsync();
        var executor = Executor(rig);

        for (var index = 0; index < 19; index++)
        {
            await executor.HandleChangeAsync(Change($"sensor.device_{index}", "on", "unavailable", $"Device {index}"));
        }

        Assert.Empty(rig.Get<AgentEvents>().Take());
    }

    static async Task<AgentRig> RigAsync()
    {
        var rig = new AgentRig();

        // The home's zone is read once, as the planner does on every pass. The watcher needs it to count a day's runs.
        await rig.Get<HomeClock>().TryZoneAsync();
        return rig;
    }

    static ExecutorService Executor(AgentRig rig)
    {
        return rig.Get<ExecutorService>();
    }

    static async Task<Agent> SaveAsync(AgentRig rig, Agent agent)
    {
        await rig.SaveAgentAsync(agent);
        return agent;
    }

    static AgentEvent AgentDone(string agentId)
    {
        return new AgentEvent { Kind = AgentEventKinds.Grubbling, Event = GrubblingEventKinds.AgentDone, AgentId = agentId };
    }

    static Agent Watching(params AgentEvent[] events)
    {
        var agent = AgentRig.WholeHomeAgent("get_states");
        agent.Events = events.ToList();
        return agent;
    }

    static AgentEvent State(string entityId, string? to = null, int? forMinutes = null)
    {
        return new AgentEvent { Kind = AgentEventKinds.State, EntityId = entityId, To = to, ForMinutes = forMinutes };
    }

    static AgentEvent Grubbling(string kind)
    {
        return new AgentEvent { Kind = AgentEventKinds.Grubbling, Event = kind };
    }

    static StateChange Change(string entityId, string from, string to, string name)
    {
        return new StateChange(
            entityId,
            EntityStates.Create(entityId, from, ("friendly_name", name)),
            EntityStates.Create(entityId, to, ("friendly_name", name)),
            "ctx-" + entityId);
    }

    // The sauna goes off, then heat, then off and heat again, as three changes from Home Assistant in a row. Only the first
    // change to heat is a crossing, and the other one is within the flutter window, so one call starts the agent at most once.
    static async Task HeatAsync(AgentRig rig)
    {
        await Executor(rig).HandleChangeAsync(Change(Sauna, "off", "heat", "Sauna"));
        await Executor(rig).HandleChangeAsync(Change(Sauna, "heat", "off", "Sauna"));
        await Executor(rig).HandleChangeAsync(Change(Sauna, "off", "heat", "Sauna"));
    }

    static async Task FreeAsync(AgentRig rig)
    {
        var queue = rig.Get<AgentQueue>();
        while (queue.Waiting > 0)
        {
            var item = await queue.NextAsync(CancellationToken.None);
            queue.Release(item.AgentId);
        }
    }
}
