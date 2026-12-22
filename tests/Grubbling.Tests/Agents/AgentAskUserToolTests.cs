using System.Text.Json;
using Grubbling.Agents;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Agents;

// The ask_user tool: a question is posted to the chat with the run's id, at most two in one run, and a test run posts nothing.
public sealed class AgentAskUserToolTests
{
    const string Question = "Which sensor measures the floor temperature?";

    [Fact]
    public async Task PostsAQuestion_WithTheRunId()
    {
        await using var rig = new AgentRig();
        var agent = AgentRig.WholeHomeAgent("get_states");

        var answer = await RunJson(rig, Question, agent);

        Assert.True(answer.GetProperty("asked").GetBoolean());
        var message = Assert.Single(await rig.Get<AgentMessageStore>().ListAsync(agent.Id));
        Assert.Equal(Question, message.Text);
        Assert.True(message.IsQuestion);
        Assert.Equal(AgentMessageFrom.Agent, message.From);
        Assert.Equal("run0001", message.RunId);
    }

    [Fact]
    public async Task AtMostTwoQuestions_InOneRun()
    {
        await using var rig = new AgentRig();
        var agent = AgentRig.WholeHomeAgent();
        await RunJson(rig, "First?", agent);
        await RunJson(rig, "Second?", agent);

        var third = await RunJson(rig, "Third?", agent);

        Assert.Equal($"This run has asked {AskUserTool.MaxPerRun} questions already. Write your summary now.", third.GetProperty("error").GetString());
        var asked = await rig.Get<AgentMessageStore>().ListAsync(agent.Id);
        Assert.Equal(["First?", "Second?"], asked.Select(message => message.Text));
    }

    // The limit is per run. Another run of the same agent may ask again.
    [Fact]
    public async Task TheLimit_IsCountedPerRun()
    {
        await using var rig = new AgentRig();
        var agent = AgentRig.WholeHomeAgent();
        await RunJson(rig, "First?", agent);
        await RunJson(rig, "Second?", agent);

        var otherRun = await RunJsonInRun(rig, "Another run?", agent, "run0002");

        Assert.True(otherRun.GetProperty("asked").GetBoolean());
        Assert.Equal(3, (await rig.Get<AgentMessageStore>().ListAsync(agent.Id)).Count);
    }

    [Fact]
    public async Task ATestRun_PostsNothing()
    {
        await using var rig = new AgentRig();
        var agent = AgentRig.WholeHomeAgent();

        var answer = await RunJson(rig, Question, agent, testRun: true);

        Assert.True(answer.GetProperty("testRun").GetBoolean());
        Assert.Empty(await rig.Get<AgentMessageStore>().ListAsync(agent.Id));
    }

    [Fact]
    public async Task RefusesEmptyText()
    {
        await using var rig = new AgentRig();

        var answer = await RunJson(rig, "   ", AgentRig.WholeHomeAgent());

        Assert.Equal("text is needed: the question for the user.", answer.GetProperty("error").GetString());
    }

    static Task<JsonElement> RunJson(AgentRig rig, string text, Agent agent, bool testRun = false)
    {
        return RunJsonInRun(rig, text, agent, "run0001", testRun);
    }

    static async Task<JsonElement> RunJsonInRun(AgentRig rig, string text, Agent agent, string runId, bool testRun = false)
    {
        var context = new AgentToolContext(agent, AgentRig.Zone, runId, testRun, new Dictionary<string, string>());
        var arguments = JsonSerializer.SerializeToElement(new { text });
        var answer = await rig.Tool("ask_user").RunAsync(arguments, context, CancellationToken.None);

        using var document = JsonDocument.Parse(answer);
        return document.RootElement.Clone();
    }
}
