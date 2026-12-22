using Grubbling.Agents;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Agents;

public sealed class AgentStoreTests
{
    static readonly DateTimeOffset Start = new(2026, 11, 1, 6, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ASavedAgent_CanBeReadBack()
    {
        using var folder = new TempDirectory();
        var store = new AgentStore(TestSettings.For(folder.Folder));
        var agent = new Agent { Name = "Sauna watch", Mission = "Watch the sauna." };

        await store.SaveAsync(agent);

        var read = await store.GetAsync(agent.Id);
        Assert.NotNull(read);
        Assert.Equal("Sauna watch", read.Name);
        Assert.Equal(AgentStatus.Active, read.Status);
        Assert.Equal(24, read.MaxRunsPerDay);
        Assert.Equal(15, read.MaxToolCalls);
        Assert.NotEqual(default, read.UpdatedUtc);
    }

    [Fact]
    public async Task SavingTheSameId_ReplacesTheAgent()
    {
        using var folder = new TempDirectory();
        var store = new AgentStore(TestSettings.For(folder.Folder));
        var agent = new Agent { Name = "First", Mission = "One." };
        await store.SaveAsync(agent);

        agent.Name = "Second";
        await store.SaveAsync(agent);

        var all = await store.ListAsync();
        var only = Assert.Single(all);
        Assert.Equal("Second", only.Name);
    }

    // The event watcher keeps its own copy of the agents and reads the file again only when this number has moved.
    [Fact]
    public async Task TheVersion_GoesUp_OnEverySaveAndDelete()
    {
        using var folder = new TempDirectory();
        var store = new AgentStore(TestSettings.For(folder.Folder));
        var agent = new Agent { Name = "Counted", Mission = "Count." };
        var before = store.Version;

        await store.SaveAsync(agent);
        var afterSave = store.Version;
        await store.DeleteAsync(agent.Id);

        Assert.True(afterSave > before);
        Assert.True(store.Version > afterSave);
    }

    [Fact]
    public async Task DeleteRemovesTheAgent_ThenSaysNotFound()
    {
        using var folder = new TempDirectory();
        var store = new AgentStore(TestSettings.For(folder.Folder));
        var agent = new Agent { Name = "Gone", Mission = "Soon." };
        await store.SaveAsync(agent);

        Assert.True(await store.DeleteAsync(agent.Id));
        Assert.False(await store.DeleteAsync(agent.Id));
        Assert.Null(await store.GetAsync(agent.Id));
    }

    [Fact]
    public async Task EachAgent_KeepsItsNewest30Runs()
    {
        using var folder = new TempDirectory();
        var store = new AgentRunStore(TestSettings.For(folder.Folder));

        for (var index = 0; index < 35; index++)
        {
            await store.SaveAsync(RunOf("aaaa1111", index));
        }

        var kept = await store.ListAsync("aaaa1111");
        Assert.Equal(AgentRunStore.KeptPerAgent, kept.Count);
        Assert.Equal(Start.AddMinutes(34), kept[0].StartedUtc);
        Assert.Equal(Start.AddMinutes(5), kept[^1].StartedUtc);
    }

    [Fact]
    public async Task ScheduledRunsOfTheLastDay_AreKeptEvenPast30()
    {
        using var folder = new TempDirectory();
        var store = new AgentRunStore(TestSettings.For(folder.Folder));

        for (var index = 0; index < 40; index++)
        {
            await store.SaveAsync(RunOf("aaaa1111", index, testRun: false));
        }

        Assert.Equal(40, (await store.ListAsync("aaaa1111")).Count);
    }

    [Fact]
    public async Task TheCapOfOneAgent_DoesNotTouchAnother()
    {
        using var folder = new TempDirectory();
        var store = new AgentRunStore(TestSettings.For(folder.Folder));
        await store.SaveAsync(RunOf("bbbb2222", 0));

        for (var index = 0; index < 31; index++)
        {
            await store.SaveAsync(RunOf("aaaa1111", index));
        }

        Assert.Single(await store.ListAsync("bbbb2222"));
    }

    [Fact]
    public async Task RunsAreListedNewestFirst()
    {
        using var folder = new TempDirectory();
        var store = new AgentRunStore(TestSettings.For(folder.Folder));
        await store.SaveAsync(RunOf("aaaa1111", 1));
        await store.SaveAsync(RunOf("aaaa1111", 3));
        await store.SaveAsync(RunOf("aaaa1111", 2));

        var runs = await store.ListAsync("aaaa1111");

        Assert.Equal(new[] { Start.AddMinutes(3), Start.AddMinutes(2), Start.AddMinutes(1) }, runs.Select(run => run.StartedUtc));
    }

    [Fact]
    public async Task DeletingAnAgent_RemovesOnlyItsRuns()
    {
        using var folder = new TempDirectory();
        var store = new AgentRunStore(TestSettings.For(folder.Folder));
        await store.SaveAsync(RunOf("aaaa1111", 1));
        await store.SaveAsync(RunOf("bbbb2222", 1));

        await store.DeleteForAgentAsync("aaaa1111");

        Assert.Empty(await store.ListAsync("aaaa1111"));
        Assert.Single(await store.ListAsync("bbbb2222"));
    }

    [Fact]
    public async Task OneRunCanBeFoundByItsAgentAndId()
    {
        using var folder = new TempDirectory();
        var store = new AgentRunStore(TestSettings.For(folder.Folder));
        var run = RunOf("aaaa1111", 1);
        await store.SaveAsync(run);

        Assert.Equal(run.Id, (await store.GetAsync("aaaa1111", run.Id))?.Id);
        Assert.Null(await store.GetAsync("bbbb2222", run.Id));
    }

    static AgentRun RunOf(string agentId, int minute, bool testRun = true)
    {
        return new AgentRun
        {
            AgentId = agentId,
            AgentName = "Watch",
            Trigger = "Test run",
            TestRun = testRun,
            StartedUtc = Start.AddMinutes(minute),
            FinishedUtc = Start.AddMinutes(minute).AddSeconds(3),
            Status = AgentRunStatus.Done,
            Summary = "Fine."
        };
    }
}
