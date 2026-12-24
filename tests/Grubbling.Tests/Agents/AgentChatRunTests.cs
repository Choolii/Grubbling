using System.Net;
using Grubbling.Agents;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Agents;

// A chat run: it answers the newest messages, its summary is posted as the agent's reply, a failed run says why,
// a paused agent still answers, and a chat run does not count against the agent's runs for the day.
public sealed class AgentChatRunTests
{
    [Fact]
    public async Task ChatRun_PostsTheSummary_AsTheAgentsReply()
    {
        await using var rig = new AgentRig();
        var agent = AgentRig.WholeHomeAgent("get_states");
        await rig.SaveAgentAsync(agent);
        await SayAsync(rig, agent.Id, "Is the floor on?", rig.Time.Now);
        rig.Replies(FakeLlm.ToolReply("The floor heating is off.", 1, 1));

        var run = await rig.Get<AgentChatRuns>().RunAsync(agent.Id, CancellationToken.None);

        Assert.NotNull(run);
        Assert.Equal(AgentChatRuns.Trigger, run.Trigger);
        Assert.Equal(AgentRunStatus.Done, run.Status);
        var reply = (await rig.Get<AgentMessageStore>().ListAsync(agent.Id)).Last();
        Assert.Equal(AgentMessageFrom.Agent, reply.From);
        Assert.Equal("The floor heating is off.", reply.Text);
        Assert.Equal(run.Id, reply.RunId);
        Assert.Equal((int)(run.FinishedUtc - run.StartedUtc).TotalSeconds, reply.WorkedSeconds);
    }

    [Fact]
    public async Task ChatRun_IsShownTheConversation()
    {
        await using var rig = new AgentRig();
        var agent = AgentRig.WholeHomeAgent();
        await rig.SaveAgentAsync(agent);
        await SayAsync(rig, agent.Id, "Is the floor on?", rig.Time.Now);
        rig.Replies(FakeLlm.ToolReply("Not yet.", 1, 1));

        await rig.Get<AgentChatRuns>().RunAsync(agent.Id, CancellationToken.None);

        Assert.Contains("Conversation with the user (newest last):", rig.App.LlmHandler.Body);
        Assert.Contains("user: Is the floor on?", rig.App.LlmHandler.Body);
    }

    [Fact]
    public async Task ChatRun_AFailedRun_PostsTheReason()
    {
        await using var rig = new AgentRig();
        var agent = AgentRig.WholeHomeAgent();
        await rig.SaveAgentAsync(agent);
        await SayAsync(rig, agent.Id, "Hello?", rig.Time.Now);
        rig.ReplyWithStatus(HttpStatusCode.InternalServerError, "{\"error\":\"The model is down.\"}");

        var run = await rig.Get<AgentChatRuns>().RunAsync(agent.Id, CancellationToken.None);

        Assert.NotNull(run);
        Assert.Equal(AgentRunStatus.Failed, run.Status);
        var reply = (await rig.Get<AgentMessageStore>().ListAsync(agent.Id)).Last();
        Assert.Equal("I could not answer: " + run.Problem, reply.Text);
    }

    // A paused agent still answers the chat. Only its scheduled and event runs wait.
    [Fact]
    public async Task ChatRun_OfAPausedAgent_StillAnswers()
    {
        await using var rig = new AgentRig();
        var agent = AgentRig.WholeHomeAgent();
        agent.Status = AgentStatus.Paused;
        await rig.SaveAgentAsync(agent);
        await SayAsync(rig, agent.Id, "Hello?", rig.Time.Now);
        rig.Replies(FakeLlm.ToolReply("Hello.", 1, 1));

        var run = await rig.Get<AgentChatRuns>().RunAsync(agent.Id, CancellationToken.None);

        Assert.Equal(AgentRunStatus.Done, run!.Status);
        Assert.Equal("Hello.", (await rig.Get<AgentMessageStore>().ListAsync(agent.Id)).Last().Text);
    }

    // A message that came in while a run was going is answered by a chat run, once the agent is free.
    [Fact]
    public async Task QueueIfUnanswered_QueuesAChatRun_WhenTheUserWroteDuringTheRun()
    {
        await using var rig = new AgentRig();
        var agent = AgentRig.WholeHomeAgent();
        var runStarted = rig.Time.Now;
        await SayAsync(rig, agent.Id, "Also the sauna?", runStarted.AddMinutes(1));

        await rig.Get<AgentChatRuns>().QueueIfUnansweredAsync(agent.Id, runStarted, CancellationToken.None);

        Assert.Equal(1, rig.Get<AgentQueue>().Waiting);
        Assert.True(rig.Get<AgentQueue>().IsBusy(agent.Id));
    }

    [Fact]
    public async Task QueueIfUnanswered_DoesNothing_WhenTheLastUserMessageIsOlderThanTheRun()
    {
        await using var rig = new AgentRig();
        var agent = AgentRig.WholeHomeAgent();
        var runStarted = rig.Time.Now;
        await SayAsync(rig, agent.Id, "Earlier.", runStarted.AddMinutes(-1));

        await rig.Get<AgentChatRuns>().QueueIfUnansweredAsync(agent.Id, runStarted, CancellationToken.None);

        Assert.Equal(0, rig.Get<AgentQueue>().Waiting);
        Assert.False(rig.Get<AgentQueue>().IsBusy(agent.Id));
    }

    [Fact]
    public async Task TryQueue_RefusesAnAgentThatIsAlreadyBusy()
    {
        await using var rig = new AgentRig();
        var chats = rig.Get<AgentChatRuns>();

        Assert.True(chats.TryQueue("agent01"));
        Assert.False(chats.TryQueue("agent01"));
        Assert.Equal(1, rig.Get<AgentQueue>().Waiting);
    }

    // The chat runs are left out of the count, so a chat does not use up the agent's runs for the day.
    [Fact]
    public async Task ChatRuns_DoNotCountAgainstTheDailyLimit()
    {
        await using var rig = new AgentRig();
        var agent = AgentRig.WholeHomeAgent();
        agent.MaxRunsPerDay = 1;
        await rig.SaveAgentAsync(agent);
        await SaveRunAsync(rig, agent, AgentChatRuns.Trigger);

        var queued = await rig.Get<AgentStarter>().StartAsync(agent, "Scheduled 05:30", AgentRig.Zone, CancellationToken.None);

        Assert.True(queued);
    }

    [Fact]
    public async Task ScheduledRuns_CountAgainstTheDailyLimit()
    {
        await using var rig = new AgentRig();
        var agent = AgentRig.WholeHomeAgent();
        agent.MaxRunsPerDay = 1;
        await rig.SaveAgentAsync(agent);
        await SaveRunAsync(rig, agent, "Scheduled 05:00");

        var queued = await rig.Get<AgentStarter>().StartAsync(agent, "Scheduled 05:30", AgentRig.Zone, CancellationToken.None);

        Assert.False(queued);
    }

    // The copy asks before it acts, whatever the agent's own mode is. The agent itself is not changed.
    [Fact]
    public void WithAskFirst_ReturnsACopyThatAsks_AndLeavesTheAgentAlone()
    {
        var agent = AgentRig.WholeHomeAgent();
        agent.ActMode = AgentActModes.ActDirectly;

        var copy = agent.WithAskFirst();

        Assert.Equal(AgentActModes.AskFirst, copy.ActMode);
        Assert.Equal(AgentActModes.ActDirectly, agent.ActMode);
        Assert.Equal(agent.Id, copy.Id);
    }

    static async Task SayAsync(AgentRig rig, string agentId, string text, DateTimeOffset at)
    {
        await rig.Get<AgentMessageStore>().AddAsync(new AgentMessage
        {
            AgentId = agentId,
            From = AgentMessageFrom.User,
            Text = text,
            TimeUtc = at
        });
    }

    static async Task SaveRunAsync(AgentRig rig, Agent agent, string trigger)
    {
        await rig.Get<AgentRunStore>().SaveAsync(new AgentRun
        {
            AgentId = agent.Id,
            AgentName = agent.Name,
            Trigger = trigger,
            StartedUtc = rig.Time.Now,
            FinishedUtc = rig.Time.Now,
            Status = AgentRunStatus.Done
        });
    }
}
