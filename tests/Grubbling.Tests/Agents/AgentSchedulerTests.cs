using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Grubbling.Agents;
using Grubbling.Executor;
using Grubbling.Planner;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Agents;

public sealed class AgentSchedulerTests
{
    // 06:30 in Stockholm on the Friday 2026-11-06 is 05:30 UTC. The rig starts there.
    [Fact]
    public async Task AnAgentDueAtItsMinute_IsQueued()
    {
        await using var rig = new AgentRig();
        var agent = await SaveAsync(rig, Scheduled("06:30"));

        await rig.Get<AgentScheduler>().RunDueAsync(AgentRig.Zone, null, CancellationToken.None);

        Assert.Equal(1, rig.Get<AgentQueue>().Waiting);
        Assert.True(rig.Get<AgentQueue>().IsBusy(agent.Id));
    }

    // The planner pass is where the schedule is looked at, so a due agent is queued by an ordinary pass.
    [Fact]
    public async Task ThePlannerPass_QueuesTheDueAgent()
    {
        await using var rig = new PlannerRig(nowUtc: new DateTimeOffset(2026, 11, 6, 5, 30, 0, TimeSpan.Zero));
        var agent = Scheduled("06:30");
        await rig.Get<AgentStore>().SaveAsync(agent);

        await rig.Get<PlannerService>().PlanDueAsync();

        Assert.Equal(1, rig.Get<AgentQueue>().Waiting);
    }

    [Fact]
    public async Task TheQueuedItem_SaysWhatStartedIt()
    {
        await using var rig = new AgentRig();
        var agent = await SaveAsync(rig, Scheduled("06:30"));

        await rig.Get<AgentScheduler>().RunDueAsync(AgentRig.Zone, null, CancellationToken.None);
        var item = await rig.Get<AgentQueue>().NextAsync(CancellationToken.None);

        Assert.Equal(agent.Id, item.AgentId);
        Assert.Equal("Scheduled 06:30", item.Trigger);
    }

    [Fact]
    public async Task AnAgentNotDueThisMinute_IsNotQueued()
    {
        await using var rig = new AgentRig();
        await SaveAsync(rig, Scheduled("06:31"));

        await rig.Get<AgentScheduler>().RunDueAsync(AgentRig.Zone, null, CancellationToken.None);

        Assert.Equal(0, rig.Get<AgentQueue>().Waiting);
    }

    // A time that passed while Grubbling was stopped is not made up. Only the current minute counts.
    [Fact]
    public async Task ATimeThatPassedWhileStopped_IsNotMadeUp()
    {
        await using var rig = new AgentRig(AgentRig.MorningUtc.AddHours(1));
        await SaveAsync(rig, Scheduled("06:30"));

        await rig.Get<AgentScheduler>().RunDueAsync(AgentRig.Zone, null, CancellationToken.None);

        Assert.Equal(0, rig.Get<AgentQueue>().Waiting);
    }

    [Fact]
    public async Task ADayNotInTheList_IsNotQueued()
    {
        await using var rig = new AgentRig();
        var agent = Scheduled("06:30");
        agent.Schedule[0].Days = ["mon", "wed"];
        await SaveAsync(rig, agent);

        await rig.Get<AgentScheduler>().RunDueAsync(AgentRig.Zone, null, CancellationToken.None);

        Assert.Equal(0, rig.Get<AgentQueue>().Waiting);
    }

    [Fact]
    public async Task ADayInTheList_IsQueued()
    {
        await using var rig = new AgentRig();
        var agent = Scheduled("06:30");
        agent.Schedule[0].Days = ["mon", "fri"];
        await SaveAsync(rig, agent);

        await rig.Get<AgentScheduler>().RunDueAsync(AgentRig.Zone, null, CancellationToken.None);

        Assert.Equal(1, rig.Get<AgentQueue>().Waiting);
    }

    [Fact]
    public async Task APausedAgent_IsNotRun()
    {
        await using var rig = new AgentRig();
        var agent = Scheduled("06:30");
        agent.Status = AgentStatus.Paused;
        await SaveAsync(rig, agent);

        await rig.Get<AgentScheduler>().RunDueAsync(AgentRig.Zone, null, CancellationToken.None);

        Assert.Equal(0, rig.Get<AgentQueue>().Waiting);
    }

    // An agent that waits or runs is not queued again, so two passes in one minute start one run.
    [Fact]
    public async Task AnAgentIsNotQueuedTwice()
    {
        await using var rig = new AgentRig();
        await SaveAsync(rig, Scheduled("06:30"));
        var scheduler = rig.Get<AgentScheduler>();

        await scheduler.RunDueAsync(AgentRig.Zone, null, CancellationToken.None);
        await scheduler.RunDueAsync(AgentRig.Zone, null, CancellationToken.None);

        Assert.Equal(1, rig.Get<AgentQueue>().Waiting);
    }

    // The pass at 06:29 saw nothing. The next pass came at 06:31, so 06:30 was never looked at: the cron run is still made.
    [Fact]
    public async Task ALatePass_StillStartsTheCronRunItSkipped()
    {
        await using var rig = new AgentRig(AgentRig.MorningUtc.AddMinutes(-1));
        var agent = Scheduled("09:00");
        agent.Cron = "30 6 * * *";
        var queue = rig.Get<AgentQueue>();
        await SaveAsync(rig, agent);
        var scheduler = rig.Get<AgentScheduler>();

        await scheduler.RunDueAsync(AgentRig.Zone, null, CancellationToken.None);
        rig.Time.Now = AgentRig.MorningUtc.AddMinutes(1);
        await scheduler.RunDueAsync(AgentRig.Zone, null, CancellationToken.None);

        Assert.Equal(1, queue.Waiting);
    }

    // A second pass in the same minute does nothing, even when the first run is already done and released.
    [Fact]
    public async Task ASecondPassInTheSameMinute_DoesNotStartAnotherRun()
    {
        await using var rig = new AgentRig();
        var agent = await SaveAsync(rig, Scheduled("06:30"));
        var queue = rig.Get<AgentQueue>();
        var scheduler = rig.Get<AgentScheduler>();

        await scheduler.RunDueAsync(AgentRig.Zone, null, CancellationToken.None);
        await queue.NextAsync(CancellationToken.None);
        queue.Release(agent.Id);
        await scheduler.RunDueAsync(AgentRig.Zone, null, CancellationToken.None);

        Assert.Equal(0, queue.Waiting);
    }

    [Fact]
    public async Task AnAgentThatIsAlreadyRunning_IsNotQueued()
    {
        await using var rig = new AgentRig();
        var agent = await SaveAsync(rig, Scheduled("06:30"));
        Assert.True(rig.Get<AgentQueue>().TryReserve(agent.Id));

        await rig.Get<AgentScheduler>().RunDueAsync(AgentRig.Zone, null, CancellationToken.None);

        Assert.Equal(0, rig.Get<AgentQueue>().Waiting);
    }

    [Fact]
    public async Task MaxRunsPerDay_StopsTheRun_AndSaysSo()
    {
        await using var rig = new AgentRig();
        var agent = Scheduled("06:30");
        agent.MaxRunsPerDay = 1;
        await SaveAsync(rig, agent);
        await rig.Get<AgentRunStore>().SaveAsync(RunAt(agent, rig.Time.Now.AddMinutes(-40), testRun: false));

        await rig.Get<AgentScheduler>().RunDueAsync(AgentRig.Zone, null, CancellationToken.None);

        Assert.Equal(0, rig.Get<AgentQueue>().Waiting);
        Assert.False(rig.Get<AgentQueue>().IsBusy(agent.Id));
        var entry = Assert.Single(await rig.Get<ActionLog>().ListAsync(100), item => item.Kind == LogKinds.Skipped);
        Assert.Contains("did not run", entry.Message);
        Assert.Contains("1 runs for today", entry.Message);
    }

    // The line about a full day is written once, not at every time the agent is due.
    [Fact]
    public async Task MaxRunsPerDay_WritesItsLineOnce()
    {
        await using var rig = new AgentRig();
        var agent = Scheduled("06:30");
        agent.MaxRunsPerDay = 1;
        await SaveAsync(rig, agent);
        await rig.Get<AgentRunStore>().SaveAsync(RunAt(agent, rig.Time.Now.AddMinutes(-40), testRun: false));
        var scheduler = rig.Get<AgentScheduler>();

        await scheduler.RunDueAsync(AgentRig.Zone, null, CancellationToken.None);
        await scheduler.RunDueAsync(AgentRig.Zone, null, CancellationToken.None);

        var entries = await rig.Get<ActionLog>().ListAsync(100);
        Assert.Single(entries, item => item.Kind == LogKinds.Skipped);
    }

    [Fact]
    public async Task TestRuns_DoNotCountTowardsTheDay()
    {
        await using var rig = new AgentRig();
        var agent = Scheduled("06:30");
        agent.MaxRunsPerDay = 1;
        await SaveAsync(rig, agent);
        await rig.Get<AgentRunStore>().SaveAsync(RunAt(agent, rig.Time.Now.AddMinutes(-40), testRun: true));

        await rig.Get<AgentScheduler>().RunDueAsync(AgentRig.Zone, null, CancellationToken.None);

        Assert.Equal(1, rig.Get<AgentQueue>().Waiting);
    }

    [Fact]
    public async Task RunsOfYesterday_DoNotCountTowardsToday()
    {
        await using var rig = new AgentRig();
        var agent = Scheduled("06:30");
        agent.MaxRunsPerDay = 1;
        await SaveAsync(rig, agent);
        await rig.Get<AgentRunStore>().SaveAsync(RunAt(agent, rig.Time.Now.AddDays(-1), testRun: false));

        await rig.Get<AgentScheduler>().RunDueAsync(AgentRig.Zone, null, CancellationToken.None);

        Assert.Equal(1, rig.Get<AgentQueue>().Waiting);
    }

    [Fact]
    public async Task TheWorker_RunsTheQueuedAgent_AndReleasesIt()
    {
        await using var rig = new AgentRig();
        rig.Replies(FakeLlm.ToolReply("Quiet.", 1, 1));
        var agent = await SaveAsync(rig, Scheduled("06:30"));
        var queue = rig.Get<AgentQueue>();
        queue.TryReserve(agent.Id);

        await Worker(rig).RunOneAsync(new AgentQueueItem(agent.Id, "Scheduled 06:30"), CancellationToken.None);

        var runs = await rig.Get<AgentRunStore>().ListAsync(agent.Id);
        var run = Assert.Single(runs);
        Assert.Equal("Scheduled 06:30", run.Trigger);
        Assert.False(run.TestRun);
        Assert.False(queue.IsBusy(agent.Id));
    }

    [Fact]
    public async Task TheWorker_SkipsAPausedAgent_AndReleasesIt()
    {
        await using var rig = new AgentRig();
        var agent = Scheduled("06:30");
        agent.Status = AgentStatus.Paused;
        await SaveAsync(rig, agent);
        var queue = rig.Get<AgentQueue>();
        queue.TryReserve(agent.Id);

        await Worker(rig).RunOneAsync(new AgentQueueItem(agent.Id, "Scheduled 06:30"), CancellationToken.None);

        Assert.Empty(await rig.Get<AgentRunStore>().ListAsync(agent.Id));
        Assert.False(queue.IsBusy(agent.Id));
    }

    [Fact]
    public async Task TheWorker_SkipsADeletedAgent_AndReleasesIt()
    {
        await using var rig = new AgentRig();
        var queue = rig.Get<AgentQueue>();
        queue.TryReserve("gone0001");

        await Worker(rig).RunOneAsync(new AgentQueueItem("gone0001", "Scheduled 06:30"), CancellationToken.None);

        Assert.False(queue.IsBusy("gone0001"));
    }

    static AgentWorker Worker(AgentRig rig)
    {
        return new AgentWorker(
            rig.App.Services.GetRequiredService<IServiceScopeFactory>(),
            rig.Get<AgentQueue>(),
            rig.Get<AgentActionStore>(),
            rig.Get<Grubbling.Settings.GrubblingSettings>(),
            NullLogger<AgentWorker>.Instance);
    }

    static async Task<Agent> SaveAsync(AgentRig rig, Agent agent)
    {
        await rig.SaveAgentAsync(agent);
        return agent;
    }

    static Agent Scheduled(string at)
    {
        var agent = AgentRig.WholeHomeAgent("get_states");
        agent.Schedule = [new AgentSchedule { At = at }];
        return agent;
    }

    static AgentRun RunAt(Agent agent, DateTimeOffset startedUtc, bool testRun)
    {
        return new AgentRun
        {
            AgentId = agent.Id,
            AgentName = agent.Name,
            Trigger = testRun ? "Test run" : "Scheduled 06:30",
            TestRun = testRun,
            StartedUtc = startedUtc,
            FinishedUtc = startedUtc.AddSeconds(5),
            Status = AgentRunStatus.Done
        };
    }
}
