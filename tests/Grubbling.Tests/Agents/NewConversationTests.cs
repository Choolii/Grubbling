using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Grubbling.Agents;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Agents;

// A new conversation in the chat: the agent no longer sees what was said and looked up before, and nothing is deleted.
// Also the details of a step, which the chat reads from the run.
public sealed class NewConversationTests
{
    const string Heater = "switch.heater";

    const string Conversations = $"/api/agents/{MainAgent.Id}/conversations";

    [Fact]
    public async Task TheAgent_SeesOnlyTheNewConversation()
    {
        await using var rig = await RigAsync();
        var client = rig.App.CreateClient();
        await AnswerWithALookUpAsync(rig);
        rig.Time.Now += TimeSpan.FromMinutes(1);

        using var started = await client.PostAsync(Conversations, null);
        rig.Time.Now += TimeSpan.FromMinutes(1);
        await SayAsync(rig, "What is the price now?");
        rig.Replies(FakeLlm.ToolReply("Low.", 1, 1));
        await rig.Get<AgentChatRuns>().RunAsync(MainAgent.Id, CancellationToken.None);

        Assert.Equal(HttpStatusCode.NoContent, started.StatusCode);
        var sent = rig.LastRequest().GetProperty("messages").ToString();
        Assert.Contains("What is the price now?", sent);
        Assert.DoesNotContain("Is the heater on?", sent);
        Assert.DoesNotContain("tool_calls", sent);
    }

    [Fact]
    public async Task TheEarlierMessages_AreKept_AndASecondPressAddsNothing()
    {
        await using var rig = await RigAsync();
        var client = rig.App.CreateClient();

        using var first = await client.PostAsync(Conversations, null);
        using var second = await client.PostAsync(Conversations, null);

        var messages = await rig.Get<AgentMessageStore>().ListAsync(MainAgent.Id);
        Assert.Equal([AgentMessageFrom.User, AgentMessageFrom.Mark], messages.Select(message => message.From));
    }

    [Fact]
    public async Task ABusyAgent_CannotStartANewConversation()
    {
        await using var rig = await RigAsync();
        rig.Get<AgentQueue>().TryReserve(MainAgent.Id);

        using var answer = await rig.App.CreateClient().PostAsync(Conversations, null);

        Assert.Equal(HttpStatusCode.Conflict, answer.StatusCode);
        Assert.Single(await rig.Get<AgentMessageStore>().ListAsync(MainAgent.Id));
    }

    [Fact]
    public async Task AnUnknownAgent_IsNotFound()
    {
        await using var rig = await RigAsync();

        using var answer = await rig.App.CreateClient().PostAsync("/api/agents/nope0000/conversations", null);

        Assert.Equal(HttpStatusCode.NotFound, answer.StatusCode);
    }

    [Fact]
    public async Task TheAgent_SeesTheChoicesTheUserPickedFrom()
    {
        await using var rig = await RigAsync();
        await rig.Get<AgentMessageStore>().AddAsync(new AgentMessage
        {
            AgentId = MainAgent.Id,
            From = AgentMessageFrom.Agent,
            Text = "Which room?",
            IsQuestion = true,
            Choices = ["Hall", "Bath"],
            TimeUtc = rig.Time.Now
        });
        rig.Replies(FakeLlm.ToolReply("Fine.", 1, 1));

        await rig.Get<AgentChatRuns>().RunAsync(MainAgent.Id, CancellationToken.None);

        Assert.Contains("Which room? (choices: Hall; Bath)", rig.LastRequest().GetProperty("messages")[0].GetProperty("content").GetString());
    }

    [Fact]
    public async Task AStepsDetails_CanBeRead_AndAFailedStepIsMarked()
    {
        await using var rig = await RigAsync();
        rig.Replies(
            FakeLlm.ToolReply(null, 1, 1, ("call_1", "get_states", "{\"entityIds\":[\"switch.heater\"]}"), ("call_2", "no_such_tool", "{}")),
            FakeLlm.ToolReply("It is on.", 1, 1));

        var run = await rig.Get<AgentChatRuns>().RunAsync(MainAgent.Id, CancellationToken.None);

        var reply = (await rig.Get<AgentMessageStore>().ListAsync(MainAgent.Id)).Last();
        Assert.Equal([false, true], reply.Steps.Select(step => step.Failed));
        var read = await rig.App.CreateClient().GetFromJsonAsync<JsonElement>($"/api/agents/{MainAgent.Id}/runs/{run!.Id}");
        Assert.Contains(Heater, read.GetProperty("steps")[0].GetProperty("answer").GetString());
    }

    static async Task AnswerWithALookUpAsync(AgentRig rig)
    {
        rig.Replies(
            FakeLlm.ToolReply(null, 1, 1, ("call_1", "get_states", "{\"entityIds\":[\"switch.heater\"]}")),
            FakeLlm.ToolReply("It is on.", 1, 1));
        await rig.Get<AgentChatRuns>().RunAsync(MainAgent.Id, CancellationToken.None);
    }

    static Task SayAsync(AgentRig rig, string text)
    {
        return rig.Get<AgentMessageStore>().AddAsync(new AgentMessage { AgentId = MainAgent.Id, Text = text, TimeUtc = rig.Time.Now });
    }

    static async Task<AgentRig> RigAsync()
    {
        var rig = new AgentRig();
        rig.SetEntity(Heater, "on");
        await SayAsync(rig, "Is the heater on?");
        return rig;
    }
}
