using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Grubbling.Agents;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Agents;

// The chat while the agent works: its steps can be followed, the user can stop it, and the next message remembers
// what was looked up.
public sealed class LiveChatTests
{
    const string Heater = "switch.heater";

    const string LookUp = "{\"entityIds\":[\"switch.heater\"]}";

    [Fact]
    public async Task ARunInTheChat_ShowsItsStepsWhileItGoes()
    {
        await using var rig = await RigAsync();
        rig.Replies(
            FakeLlm.ToolReply("I will look.", 1, 1, ("call_1", "get_states", LookUp)),
            FakeLlm.ToolReply("It is on.", 1, 1));

        List<LiveItem> seen = [];
        var calls = 0;
        rig.App.LlmHandler.BeforeResponse = SeeAsync;

        await rig.Get<AgentChatRuns>().RunAsync(MainAgent.Id, CancellationToken.None);

        Assert.Equal("I will look.", seen[0].Text);
        Assert.Equal("get_states", seen[1].Tool);
        Assert.True(seen[1].Done);
        Assert.Null(rig.Get<LiveRuns>().Find(MainAgent.Id));

        // The hook runs once for each time it is set, so the first call sets it again for the second.
        Task SeeAsync()
        {
            calls++;
            seen = rig.Get<LiveRuns>().Find(MainAgent.Id)!.Items();
            if (calls == 1)
            {
                rig.App.LlmHandler.BeforeResponse = SeeAsync;
            }

            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task TheReply_KeepsItsSteps()
    {
        await using var rig = await RigAsync();
        rig.Replies(
            FakeLlm.ToolReply(null, 1, 1, ("call_1", "get_states", LookUp)),
            FakeLlm.ToolReply("It is on.", 1, 1));

        await rig.Get<AgentChatRuns>().RunAsync(MainAgent.Id, CancellationToken.None);

        var reply = (await rig.Get<AgentMessageStore>().ListAsync(MainAgent.Id)).Last();
        Assert.Equal("get_states", Assert.Single(reply.Steps).Tool);
    }

    [Fact]
    public async Task Stop_EndsTheRun_SavesIt_AndSaysSo()
    {
        await using var rig = await RigAsync();
        rig.App.LlmHandler.NeverAnswers = true;
        var client = rig.App.CreateClient();

        var running = rig.Get<AgentChatRuns>().RunAsync(MainAgent.Id, CancellationToken.None);
        using var stopped = await client.PostAsync($"/api/agents/{MainAgent.Id}/live/stop", null);
        var run = await running.WaitAsync(TimeSpan.FromSeconds(20));

        Assert.Equal(HttpStatusCode.Accepted, stopped.StatusCode);
        Assert.Equal(AgentRunStatus.Stopped, run!.Status);
        Assert.Single(await rig.Get<AgentRunStore>().ListAsync(MainAgent.Id));
        Assert.Equal("Stopped.", (await rig.Get<AgentMessageStore>().ListAsync(MainAgent.Id)).Last().Text);
    }

    [Fact]
    public async Task Stop_WorksBeforeTheRunHasStarted()
    {
        await using var rig = await RigAsync();
        var chats = rig.Get<AgentChatRuns>();
        chats.TryQueue(MainAgent.Id);
        rig.Get<LiveRuns>().Find(MainAgent.Id)!.Stop();

        var run = await chats.RunAsync(MainAgent.Id, CancellationToken.None);

        Assert.Equal(AgentRunStatus.Stopped, run!.Status);
        Assert.Empty(rig.App.LlmHandler.Calls);
    }

    [Fact]
    public async Task Stop_WithNothingToStop_IsNotFound()
    {
        await using var rig = await RigAsync();

        using var answer = await rig.App.CreateClient().PostAsync($"/api/agents/{MainAgent.Id}/live/stop", null);

        Assert.Equal(HttpStatusCode.NotFound, answer.StatusCode);
    }

    [Fact]
    public async Task Live_SaysWhetherTheAgentIsBusy_AndCanBeStopped()
    {
        await using var rig = await RigAsync();
        var client = rig.App.CreateClient();

        var idle = await client.GetFromJsonAsync<JsonElement>($"/api/agents/{MainAgent.Id}/live");
        rig.Get<AgentChatRuns>().TryQueue(MainAgent.Id);
        var queued = await client.GetFromJsonAsync<JsonElement>($"/api/agents/{MainAgent.Id}/live");

        Assert.False(idle.GetProperty("busy").GetBoolean());
        Assert.False(idle.GetProperty("canStop").GetBoolean());
        Assert.True(queued.GetProperty("busy").GetBoolean());
        Assert.True(queued.GetProperty("canStop").GetBoolean());
    }

    [Fact]
    public async Task AChatRun_DoesNotWaitBehindAScheduledRun()
    {
        var queue = new AgentQueue();
        queue.Enqueue(new AgentQueueItem("agent01", "Scheduled 05:30"));
        queue.Enqueue(new AgentQueueItem("agent02", AgentChatRuns.Trigger));

        var chat = await queue.NextChatAsync(CancellationToken.None);

        Assert.Equal("agent02", chat.AgentId);
        Assert.Equal(1, queue.Waiting);
    }

    [Fact]
    public async Task TheNextMessage_RemembersWhatWasLookedUp()
    {
        await using var rig = await RigAsync();
        rig.Replies(
            FakeLlm.ToolReply(null, 1, 1, ("call_1", "get_states", LookUp)),
            FakeLlm.ToolReply("It is on.", 1, 1));
        var chats = rig.Get<AgentChatRuns>();
        await chats.RunAsync(MainAgent.Id, CancellationToken.None);

        await chats.RunAsync(MainAgent.Id, CancellationToken.None);

        var sent = rig.LastRequest().GetProperty("messages").EnumerateArray().ToList();
        Assert.Equal("get_states", sent[2].GetProperty("tool_calls")[0].GetProperty("function").GetProperty("name").GetString());
        Assert.Equal("tool", sent[3].GetProperty("role").GetString());
        Assert.Contains(Heater, sent[3].GetProperty("content").GetString());
        Assert.Equal(sent[2].GetProperty("tool_calls")[0].GetProperty("id").GetString(), sent[3].GetProperty("tool_call_id").GetString());
        Assert.Equal(AgentLoop.StartMessage, sent[4].GetProperty("content").GetString());
    }

    [Fact]
    public void EarlierLookups_KeepTheNewestStepsOfALongRun_WithinTheLimit()
    {
        var steps = Enumerable.Range(0, 40).Select(index => new AgentStep("get_states", "{cut", $"{index}:" + new string('x', 1500), 1)).ToList();
        var run = new AgentRun { Trigger = AgentChatRuns.Trigger, Steps = steps };

        var messages = EarlierLookups.Messages([run], AgentRig.Zone);

        var answers = messages.Where(message => message.Role == "tool").ToList();
        Assert.StartsWith("39:", answers[^1].Content);
        Assert.InRange(answers.Sum(answer => answer.Content!.Length), 1, EarlierLookups.TextLimit);
        Assert.All(messages[1].ToolCalls!, call => Assert.Equal("{}", call.ArgumentsJson));
        Assert.All(messages[1].ToolCalls!, call => Assert.Equal(9, call.Id.Length));
    }

    [Fact]
    public void EarlierLookups_LeaveOutRunsThatWereNotInTheChat()
    {
        var run = new AgentRun { Trigger = "Scheduled 07:00", Steps = [new AgentStep("get_states", "{}", "on", 1)] };

        Assert.Empty(EarlierLookups.Messages([run], AgentRig.Zone));
    }

    static async Task<AgentRig> RigAsync()
    {
        var rig = new AgentRig();
        rig.SetEntity(Heater, "on");
        await rig.Get<AgentMessageStore>().AddAsync(new AgentMessage
        {
            AgentId = MainAgent.Id,
            Text = "Is the heater on?",
            TimeUtc = rig.Time.Now
        });
        return rig;
    }
}
