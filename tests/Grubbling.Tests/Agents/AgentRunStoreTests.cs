using Grubbling.Agents;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Agents;

public sealed class AgentRunStoreTests
{
    static readonly DateTimeOffset Start = new(2026, 11, 1, 6, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task OnlyTheNewestRuns_KeepTheirPrompt()
    {
        using var folder = new TempDirectory();
        var store = new AgentRunStore(TestSettings.For(folder.Folder));

        var total = AgentRunStore.PromptsKeptPerAgent + 2;
        for (var hour = 0; hour < total; hour++)
        {
            await store.SaveAsync(RunWithPrompt("a1", hour));
        }

        var runs = await store.ListAsync("a1");
        Assert.Equal(total, runs.Count);
        Assert.All(runs.Take(AgentRunStore.PromptsKeptPerAgent), run => Assert.NotNull(run.Prompt));
        Assert.All(runs.Skip(AgentRunStore.PromptsKeptPerAgent), run =>
        {
            Assert.Null(run.Prompt);
            Assert.Empty(run.Replies);
            Assert.Single(run.Steps);
        });
    }

    [Fact]
    public async Task AnotherAgentsRuns_KeepTheirPrompt()
    {
        using var folder = new TempDirectory();
        var store = new AgentRunStore(TestSettings.For(folder.Folder));
        await store.SaveAsync(RunWithPrompt("other", 0));

        for (var hour = 1; hour <= AgentRunStore.PromptsKeptPerAgent + 1; hour++)
        {
            await store.SaveAsync(RunWithPrompt("a1", hour));
        }

        var other = Assert.Single(await store.ListAsync("other"));
        Assert.NotNull(other.Prompt);
    }

    static AgentRun RunWithPrompt(string agentId, int hour)
    {
        return new AgentRun
        {
            AgentId = agentId,
            StartedUtc = Start.AddHours(hour),
            FinishedUtc = Start.AddHours(hour).AddSeconds(5),
            Prompt = "You are an agent.",
            Replies = [new AgentReply("Done.", 1)],
            Steps = [new AgentStep("get_states", "{}", "{}", 3)]
        };
    }
}
