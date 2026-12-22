using Grubbling.Agents;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Agents;

// The notes and the conversation in the prompt: the notes are read at every run, the conversation only in a chat run.
public sealed class AgentPromptMemoryTests
{
    const string Floor = "The floor sensor reads the floor, not the air.";

    [Fact]
    public void WithoutNotes_SaysTheAgentHasNone()
    {
        var prompt = AgentPrompt.Build(AgentRig.WholeHomeAgent(), "Test run", AgentRig.MorningUtc, AgentRig.Zone);

        Assert.Contains("You have no notes yet.", prompt);
        Assert.DoesNotContain("Conversation with the user", prompt);
    }

    [Fact]
    public void WithNotes_ListsEachNoteWithItsId_AfterTheMission()
    {
        var agent = AgentRig.WholeHomeAgent();
        var notes = new List<AgentNote> { Note(agent, "ab12cd34", Floor) };

        var prompt = AgentPrompt.Build(agent, "Test run", AgentRig.MorningUtc, AgentRig.Zone, notes);

        Assert.Contains("Your notes (your own memory, newest last):\n- [ab12cd34] " + Floor, prompt);
        Assert.True(prompt.IndexOf("Mission:", StringComparison.Ordinal) < prompt.IndexOf("Your notes (your own memory", StringComparison.Ordinal));
    }

    [Fact]
    public void WithConversation_ShowsEachMessageInTheHomesTime()
    {
        var agent = AgentRig.WholeHomeAgent();
        var conversation = new List<AgentMessage>
        {
            new() { AgentId = agent.Id, From = AgentMessageFrom.User, Text = "Hello?", TimeUtc = AgentRig.MorningUtc.AddMinutes(30) },
            new() { AgentId = agent.Id, From = AgentMessageFrom.Agent, Text = "Hi.", TimeUtc = AgentRig.MorningUtc.AddMinutes(31) }
        };

        var prompt = AgentPrompt.Build(agent, AgentChatRuns.Trigger, AgentRig.MorningUtc, AgentRig.Zone, null, conversation);

        Assert.Contains("Conversation with the user (newest last):\n[2026-11-06 07:00] user: Hello?\n[2026-11-06 07:01] agent: Hi.", prompt);
    }

    [Fact]
    public async Task ARun_HasTheNotes_AndAChatRun_HasTheConversation()
    {
        await using var rig = new AgentRig();
        var agent = AgentRig.WholeHomeAgent();
        await rig.Get<AgentNoteStore>().TryAddAsync(Note(agent, "ab12cd34", Floor));
        await rig.Get<AgentMessageStore>().AddAsync(new AgentMessage
        {
            AgentId = agent.Id,
            From = AgentMessageFrom.User,
            Text = "Is the floor on?",
            TimeUtc = rig.Time.Now
        });
        rig.Replies(FakeLlm.ToolReply("Ok.", 1, 1), FakeLlm.ToolReply("Ok.", 1, 1));

        await rig.Get<AgentRunner>().RunAsync(agent, "Scheduled 07:00", true, CancellationToken.None);
        Assert.Contains("[ab12cd34] " + Floor, rig.App.LlmHandler.Body);
        Assert.DoesNotContain("Conversation with the user", rig.App.LlmHandler.Body);

        await rig.Get<AgentRunner>().RunAsync(agent, AgentChatRuns.Trigger, true, CancellationToken.None);
        Assert.Contains("user: Is the floor on?", rig.App.LlmHandler.Body);
    }

    // A chat run is shown the newest twenty messages only, so the prompt stays short.
    [Fact]
    public async Task AChatRun_IsShownTheNewestTwentyMessages()
    {
        await using var rig = new AgentRig();
        var agent = AgentRig.WholeHomeAgent();
        for (var number = 1; number <= 25; number++)
        {
            await rig.Get<AgentMessageStore>().AddAsync(new AgentMessage
            {
                AgentId = agent.Id,
                From = AgentMessageFrom.User,
                Text = $"Message {number:00}",
                TimeUtc = rig.Time.Now.AddMinutes(number)
            });
        }
        rig.Replies(FakeLlm.ToolReply("Ok.", 1, 1));

        await rig.Get<AgentRunner>().RunAsync(agent, AgentChatRuns.Trigger, true, CancellationToken.None);

        Assert.DoesNotContain("Message 05", rig.App.LlmHandler.Body);
        Assert.Contains("Message 06", rig.App.LlmHandler.Body);
        Assert.Contains("Message 25", rig.App.LlmHandler.Body);
    }

    static AgentNote Note(Agent agent, string id, string text)
    {
        return new AgentNote { Id = id, AgentId = agent.Id, Text = text };
    }
}
