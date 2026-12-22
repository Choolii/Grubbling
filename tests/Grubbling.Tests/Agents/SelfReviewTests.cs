using Grubbling.Agents;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Agents;

public sealed class SelfReviewTests
{
    static readonly DateTimeOffset Now = new(2026, 11, 20, 2, 0, 0, TimeSpan.Zero);

    // 03:00 in Stockholm on the Friday 2026-11-06 is 02:00 UTC.
    static readonly DateTimeOffset ReviewMinuteUtc = new(2026, 11, 6, 2, 0, 0, TimeSpan.Zero);

    [Fact]
    public void IsDue_WhenNeverReviewed_AndEnoughRuns()
    {
        var runs = Runs(SelfReview.MinRuns, daysAgo: 1);

        Assert.True(SelfReview.IsDue(runs, Now));
    }

    [Fact]
    public void IsNotDue_WithTooFewRuns()
    {
        var runs = Runs(SelfReview.MinRuns - 1, daysAgo: 1);

        Assert.False(SelfReview.IsDue(runs, Now));
    }

    [Fact]
    public void IsNotDue_WithinAWeekOfTheLastReview()
    {
        var runs = Runs(5, daysAgo: 1);
        runs.Add(Run(SelfReview.Trigger, daysAgo: 3));

        Assert.False(SelfReview.IsDue(runs, Now));
    }

    [Fact]
    public void IsDue_AWeekAfterTheLastReview_CountingOnlyTheRunsSince()
    {
        var runs = Runs(SelfReview.MinRuns, daysAgo: 1);
        runs.Add(Run(SelfReview.Trigger, daysAgo: 8));
        runs.Add(Run("Scheduled 07:00", daysAgo: 9));

        Assert.True(SelfReview.IsDue(runs, Now));
        Assert.Equal(SelfReview.MinRuns, SelfReview.RunsToReview(runs).Count);
    }

    [Fact]
    public void AFailedReview_DoesNotCount_SoTheNextNightTriesAgain()
    {
        var runs = Runs(SelfReview.MinRuns, daysAgo: 1);
        runs.Add(Run(SelfReview.Trigger, hoursAgo: 2) with { Status = AgentRunStatus.Failed });

        Assert.True(SelfReview.IsDue(runs, Now));
    }

    [Fact]
    public void TestRuns_AreNotReviewed()
    {
        var runs = Runs(SelfReview.MinRuns - 1, daysAgo: 1);
        runs.Add(Run("Test run", daysAgo: 1) with { TestRun = true });

        Assert.False(SelfReview.IsDue(runs, Now));
    }

    [Fact]
    public void RunsToReview_AreNewestFirst_AndAtMostMaxRuns()
    {
        var runs = Enumerable.Range(0, SelfReview.MaxRuns + 5).Select(hour => Run("Scheduled", hoursAgo: hour)).ToList();

        var reviewed = SelfReview.RunsToReview(runs);

        Assert.Equal(SelfReview.MaxRuns, reviewed.Count);
        Assert.True(reviewed[0].StartedUtc > reviewed[1].StartedUtc);
    }

    [Fact]
    public void ForReview_LeavesNoToolsAndNoRights()
    {
        var agent = AgentRig.WholeHomeAgent("get_states", "notify");
        agent.Actions = [new AgentActionRight()];
        agent.Instructions = ["abc"];

        var copy = SelfReview.ForReview(agent);

        Assert.Empty(copy.Tools);
        Assert.Empty(copy.Actions);
        Assert.Empty(copy.Instructions);
        Assert.Equal(2, agent.Tools.Count);
    }

    [Fact]
    public async Task TheReview_IsOfferedOnlyTheToolsEveryAgentHas_AndReadsItsRuns()
    {
        await using var rig = new AgentRig();
        var agent = AgentRig.WholeHomeAgent("get_states");
        await rig.SaveAgentAsync(agent);
        await rig.Get<AgentRunStore>().SaveAsync(Run("Scheduled 07:00", daysAgo: 1) with
        {
            AgentId = agent.Id,
            StartedUtc = AgentRig.MorningUtc.AddHours(-2),
            Summary = "The floor heating stayed off."
        });
        rig.Replies(FakeLlm.ToolReply("Mostly useful.", 10, 2));

        var run = await rig.Get<AgentRunner>().RunAsync(agent, SelfReview.Trigger, false, CancellationToken.None);

        Assert.Equal("Mostly useful.", run.Summary);
        var offered = rig.LastRequest().GetProperty("tools").EnumerateArray()
            .Select(tool => tool.GetProperty("function").GetProperty("name").GetString())
            .ToHashSet();
        Assert.Equal(new HashSet<string?> { RememberTool.ToolName, AskUserTool.ToolName }, offered);
        Assert.Contains("weekly look back", run.Prompt);
        Assert.Contains("The floor heating stayed off.", run.Prompt);
    }

    [Fact]
    public async Task TheScheduler_QueuesADueReview_AtThreeAtNight()
    {
        await using var rig = new AgentRig(nowUtc: ReviewMinuteUtc);
        var agent = AgentRig.WholeHomeAgent("get_states");
        await rig.SaveAgentAsync(agent);
        foreach (var hour in Enumerable.Range(1, SelfReview.MinRuns))
        {
            await rig.Get<AgentRunStore>().SaveAsync(Run("Scheduled 07:00", hoursAgo: 0) with
            {
                AgentId = agent.Id,
                StartedUtc = ReviewMinuteUtc.AddHours(-hour)
            });
        }

        await rig.Get<AgentScheduler>().RunDueAsync(AgentRig.Zone, null, CancellationToken.None);
        var item = await rig.Get<AgentQueue>().NextAsync(CancellationToken.None);

        Assert.Equal(agent.Id, item.AgentId);
        Assert.Equal(SelfReview.Trigger, item.Trigger);
    }

    [Fact]
    public async Task TheStore_KeepsTheNewestReview_PastTheRunsItKeeps()
    {
        using var folder = new TempDirectory();
        var store = new AgentRunStore(TestSettings.For(folder.Folder));
        await store.SaveAsync(Run(SelfReview.Trigger, daysAgo: 3) with { AgentId = "a1" });

        for (var hour = 0; hour < AgentRunStore.KeptPerAgent + 2; hour++)
        {
            await store.SaveAsync(Run("Test run", hoursAgo: hour) with { AgentId = "a1", TestRun = true });
        }

        var kept = await store.ListAsync("a1");
        Assert.NotNull(SelfReview.LastReview(kept));
    }

    static List<AgentRun> Runs(int count, int daysAgo)
    {
        return Enumerable.Range(0, count).Select(index => Run("Scheduled 07:00", daysAgo: daysAgo) with
        {
            StartedUtc = Now.AddDays(-daysAgo).AddMinutes(-index)
        }).ToList();
    }

    static AgentRun Run(string trigger, int daysAgo = 0, int hoursAgo = 0)
    {
        var started = Now.AddDays(-daysAgo).AddHours(-hoursAgo);
        return new AgentRun
        {
            AgentId = "a1",
            Trigger = trigger,
            StartedUtc = started,
            FinishedUtc = started.AddSeconds(10),
            Summary = "Fine."
        };
    }
}
