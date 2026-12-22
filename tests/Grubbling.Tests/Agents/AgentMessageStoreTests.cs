using Grubbling.Agents;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Agents;

// The chat's store: each agent keeps its newest messages only, and reading the chat marks only the agent's own messages read.
public sealed class AgentMessageStoreTests
{
    [Fact]
    public async Task KeepsTheNewest200Messages_OfEachAgent()
    {
        await using var rig = new AgentRig();
        var store = rig.Get<AgentMessageStore>();
        var start = AgentRig.MorningUtc;
        await store.AddAsync(new AgentMessage { AgentId = "other", Text = "Another agent.", TimeUtc = start });
        for (var number = 0; number <= AgentMessageRules.KeptPerAgent; number++)
        {
            await store.AddAsync(new AgentMessage { AgentId = "mine123", Text = $"Message {number}", TimeUtc = start.AddMinutes(number) });
        }

        var mine = await store.ListAsync("mine123");
        var others = await store.ListAsync("other");

        Assert.Equal(AgentMessageRules.KeptPerAgent, mine.Count);
        Assert.Equal("Message 1", mine[0].Text);
        Assert.Single(others);
    }

    [Fact]
    public async Task MarkRead_MarksOnlyTheAgentsOwnMessages()
    {
        await using var rig = new AgentRig();
        var store = rig.Get<AgentMessageStore>();
        var now = AgentRig.MorningUtc;
        await store.AddAsync(new AgentMessage { AgentId = "mine123", From = AgentMessageFrom.User, Text = "Hello.", TimeUtc = now });
        await store.AddAsync(new AgentMessage { AgentId = "mine123", From = AgentMessageFrom.Agent, Text = "Hi.", TimeUtc = now.AddMinutes(1) });

        await store.MarkReadAsync("mine123", now.AddMinutes(2));

        var messages = await store.ListAsync("mine123");
        Assert.Null(messages[0].ReadUtc);
        Assert.Equal(now.AddMinutes(2), messages[1].ReadUtc);
    }
}
