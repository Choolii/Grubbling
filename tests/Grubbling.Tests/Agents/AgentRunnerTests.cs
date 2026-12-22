using System.Net;
using System.Text.Json;
using Grubbling.Agents;
using Grubbling.Executor;
using Grubbling.Llm;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Agents;

public sealed class AgentRunnerTests
{
    const string Heater = "switch.floor_heat";

    [Fact]
    public async Task OneToolCall_ThenASummary()
    {
        await using var rig = new AgentRig();
        rig.SetEntity(Heater, "off", null, ("friendly_name", "Floor heating"));
        rig.Replies(
            FakeLlm.ToolReply(null, 10, 2, ("call_1", "get_states", $"{{\"entityIds\":[\"{Heater}\"]}}")),
            FakeLlm.ToolReply("The floor heating is off.", 20, 5));
        var agent = AgentRig.WholeHomeAgent("get_states");

        var run = await rig.Get<AgentRunner>().RunAsync(agent, "Test run", true, CancellationToken.None);

        Assert.Equal(AgentRunStatus.Done, run.Status);
        Assert.Equal("The floor heating is off.", run.Summary);
        Assert.Null(run.Problem);
        var step = Assert.Single(run.Steps);
        Assert.Equal("get_states", step.Tool);
        Assert.Contains("Floor heating", step.Answer);
    }

    [Fact]
    public async Task TheRunKeepsItsPrompt_AndWhatTheModelWrote_BetweenItsSteps()
    {
        await using var rig = new AgentRig();
        rig.SetEntity(Heater, "off");
        rig.Replies(
            FakeLlm.ToolReply("Let me look at the heater.", 10, 2, ("call_1", "get_states", $"{{\"entityIds\":[\"{Heater}\"]}}")),
            FakeLlm.ToolReply("The floor heating is off.", 20, 5));
        var agent = AgentRig.WholeHomeAgent("get_states");

        var run = await rig.Get<AgentRunner>().RunAsync(agent, "Test run", true, CancellationToken.None);

        Assert.Contains(agent.Mission, run.Prompt);
        Assert.Equal(
            [new AgentReply("Let me look at the heater.", 0), new AgentReply("The floor heating is off.", 1)],
            run.Replies);
    }

    [Fact]
    public async Task TheTokensOfEveryCallAreSummed()
    {
        await using var rig = new AgentRig();
        rig.SetEntity(Heater, "off");
        rig.Replies(
            FakeLlm.ToolReply(null, 10, 2, ("call_1", "get_states", $"{{\"entityIds\":[\"{Heater}\"]}}")),
            FakeLlm.ToolReply("Done.", 20, 5));

        var run = await rig.Get<AgentRunner>().RunAsync(AgentRig.WholeHomeAgent("get_states"), "Test run", true, CancellationToken.None);

        Assert.Equal(new TokenUsage(30, 7), run.Usage);
        Assert.Equal("test-model", run.ModelName);
    }

    [Fact]
    public async Task TwoRoundsOfTools_ThenASummary_SendTheAnswersBack()
    {
        await using var rig = new AgentRig();
        rig.SetEntity(Heater, "on");
        rig.Replies(
            FakeLlm.ToolReply(null, 1, 1, ("call_1", "get_states", $"{{\"entityIds\":[\"{Heater}\"]}}")),
            FakeLlm.ToolReply(null, 1, 1, ("call_2", "get_states", $"{{\"entityIds\":[\"{Heater}\"]}}")),
            FakeLlm.ToolReply("Heating.", 1, 1));

        var run = await rig.Get<AgentRunner>().RunAsync(AgentRig.WholeHomeAgent("get_states"), "Test run", true, CancellationToken.None);

        Assert.Equal(AgentRunStatus.Done, run.Status);
        Assert.Equal(2, run.Steps.Count);

        // The last call carried both answers, each named by the call it answers.
        var sent = rig.LastRequest().GetProperty("messages").EnumerateArray().ToList();
        var answers = sent.Where(message => message.GetProperty("role").GetString() == "tool").Select(message => message.GetProperty("tool_call_id").GetString()!).ToList();
        Assert.Equal(["call_1", "call_2"], answers);
    }

    [Fact]
    public async Task AToolNotOnTheAgentsList_IsRefused_ButTheRunGoesOn()
    {
        await using var rig = new AgentRig();
        rig.Replies(
            FakeLlm.ToolReply(null, 1, 1, ("call_1", "find_entities", "{\"query\":\"heat\"}")),
            FakeLlm.ToolReply("Nothing to see.", 1, 1));

        var run = await rig.Get<AgentRunner>().RunAsync(AgentRig.WholeHomeAgent("get_states"), "Test run", true, CancellationToken.None);

        Assert.Equal(AgentRunStatus.Done, run.Status);
        var step = Assert.Single(run.Steps);
        Assert.Equal("find_entities", step.Tool);
        Assert.Contains("is not in this agent's toolkit", step.Answer);
    }

    [Fact]
    public async Task AToolThatDoesNotExist_IsRefusedToo()
    {
        await using var rig = new AgentRig();
        rig.Replies(
            FakeLlm.ToolReply(null, 1, 1, ("call_1", "launch_rocket", "{}")),
            FakeLlm.ToolReply("Done.", 1, 1));
        var agent = AgentRig.WholeHomeAgent("launch_rocket");

        var run = await rig.Get<AgentRunner>().RunAsync(agent, "Test run", true, CancellationToken.None);

        Assert.Contains("is not in this agent's toolkit", Assert.Single(run.Steps).Answer);
    }

    [Fact]
    public async Task ArgumentsThatAreNotJson_AreAnsweredWithAnError()
    {
        await using var rig = new AgentRig();
        rig.Replies(
            FakeLlm.ToolReply(null, 1, 1, ("call_1", "get_states", "{not json")),
            FakeLlm.ToolReply("Done.", 1, 1));

        var run = await rig.Get<AgentRunner>().RunAsync(AgentRig.WholeHomeAgent("get_states"), "Test run", true, CancellationToken.None);

        Assert.Equal(AgentRunStatus.Done, run.Status);
        Assert.Contains("not valid JSON", Assert.Single(run.Steps).Answer);
    }

    [Fact]
    public async Task ACallPastTheToolLimit_IsNotRun_ButStillGetsAnAnswer()
    {
        await using var rig = new AgentRig();
        rig.SetEntity(Heater, "on");
        var agent = AgentRig.WholeHomeAgent("get_states");
        agent.MaxToolCalls = 1;
        rig.Replies(
            FakeLlm.ToolReply(null, 1, 1, ("call_1", "get_states", $"{{\"entityIds\":[\"{Heater}\"]}}"), ("call_2", "get_states", $"{{\"entityIds\":[\"{Heater}\"]}}")),
            FakeLlm.ToolReply("Stopped.", 1, 1));

        var run = await rig.Get<AgentRunner>().RunAsync(agent, "Test run", true, CancellationToken.None);

        Assert.Equal(AgentRunStatus.Capped, run.Status);
        Assert.Single(run.Steps);
        var sent = rig.LastRequest().GetProperty("messages").EnumerateArray().ToList();
        var refused = sent.Single(message => message.GetProperty("role").GetString() == "tool" && message.GetProperty("tool_call_id").GetString() == "call_2");
        Assert.Contains("used its tool calls", refused.GetProperty("content").GetString());
    }

    [Fact]
    public async Task TheToolCallCap_LeadsToASummaryAskedWithoutTools()
    {
        await using var rig = new AgentRig();
        rig.SetEntity(Heater, "on");
        var agent = AgentRig.WholeHomeAgent("get_states");
        agent.MaxToolCalls = 2;
        rig.Replies(
            FakeLlm.ToolReply(null, 1, 1, ("call_1", "get_states", $"{{\"entityIds\":[\"{Heater}\"]}}")),
            FakeLlm.ToolReply(null, 1, 1, ("call_2", "get_states", $"{{\"entityIds\":[\"{Heater}\"]}}")),
            FakeLlm.ToolReply("Heating all the time.", 1, 1));

        var run = await rig.Get<AgentRunner>().RunAsync(agent, "Test run", true, CancellationToken.None);

        Assert.Equal(AgentRunStatus.Capped, run.Status);
        Assert.Equal("Heating all the time.", run.Summary);
        Assert.Equal(2, run.Steps.Count);

        var last = rig.LastRequest();
        Assert.False(last.TryGetProperty("tools", out _));
        var lastMessage = last.GetProperty("messages").EnumerateArray().Last();
        Assert.Equal(AgentLoop.StopMessage, lastMessage.GetProperty("content").GetString());
    }

    [Fact]
    public async Task TheTwoMinuteLimit_LeadsToASummary()
    {
        await using var rig = new AgentRig();
        rig.SetEntity(Heater, "on");

        // The first call takes three minutes, so the run is out of time when the next call would start.
        rig.App.LlmHandler.BeforeResponse = () =>
        {
            rig.Time.Now = rig.Time.Now.AddMinutes(3);
            return Task.CompletedTask;
        };
        rig.Replies(
            FakeLlm.ToolReply(null, 1, 1, ("call_1", "get_states", $"{{\"entityIds\":[\"{Heater}\"]}}")),
            FakeLlm.ToolReply("Out of time, so here is the summary.", 1, 1));

        var run = await rig.Get<AgentRunner>().RunAsync(AgentRig.WholeHomeAgent("get_states"), "Test run", true, CancellationToken.None);

        Assert.Equal(AgentRunStatus.Capped, run.Status);
        Assert.Equal("Out of time, so here is the summary.", run.Summary);
        Assert.Single(run.Steps);
    }

    [Fact]
    public async Task AFinishedRun_PublishesThatAnotherAgentFinished()
    {
        await using var rig = new AgentRig();
        rig.Replies(FakeLlm.ToolReply("All quiet.", 1, 1));
        var agent = AgentRig.WholeHomeAgent("get_states");

        var run = await rig.Get<AgentRunner>().RunAsync(agent, "Scheduled 06:30", false, CancellationToken.None);

        Assert.Equal(AgentRunStatus.Done, run.Status);
        var published = Assert.Single(rig.Get<AgentEvents>().Take());
        Assert.Equal(GrubblingEventKinds.AgentDone, published.Kind);
        Assert.Equal(agent.Name, published.Text);
        Assert.Equal(agent.Id, published.AgentId);
    }

    [Fact]
    public async Task ATestRun_PublishesNothing()
    {
        await using var rig = new AgentRig();
        rig.Replies(FakeLlm.ToolReply("All quiet.", 1, 1));

        var run = await rig.Get<AgentRunner>().RunAsync(AgentRig.WholeHomeAgent("get_states"), "Test run", true, CancellationToken.None);

        Assert.Equal(AgentRunStatus.Done, run.Status);
        Assert.Empty(rig.Get<AgentEvents>().Take());
    }

    [Fact]
    public async Task AFailedRun_PublishesNothing()
    {
        await using var rig = new AgentRig();
        rig.ReplyWithStatus(HttpStatusCode.InternalServerError, "{\"error\":\"overloaded\"}");

        var run = await rig.Get<AgentRunner>().RunAsync(AgentRig.WholeHomeAgent("get_states"), "Scheduled 06:30", false, CancellationToken.None);

        Assert.Equal(AgentRunStatus.Failed, run.Status);
        Assert.Empty(rig.Get<AgentEvents>().Take());
    }

    [Fact]
    public async Task ACappedRun_PublishesNothing()
    {
        await using var rig = new AgentRig();
        rig.SetEntity(Heater, "on");
        rig.App.LlmHandler.BeforeResponse = () =>
        {
            rig.Time.Now = rig.Time.Now.AddMinutes(3);
            return Task.CompletedTask;
        };
        rig.Replies(
            FakeLlm.ToolReply(null, 1, 1, ("call_1", "get_states", $"{{\"entityIds\":[\"{Heater}\"]}}")),
            FakeLlm.ToolReply("Out of time, so here is the summary.", 1, 1));

        var run = await rig.Get<AgentRunner>().RunAsync(AgentRig.WholeHomeAgent("get_states"), "Scheduled 06:30", false, CancellationToken.None);

        Assert.Equal(AgentRunStatus.Capped, run.Status);
        Assert.Empty(rig.Get<AgentEvents>().Take());
    }

    [Fact]
    public async Task AFailedAiCall_GivesAFailedRun_WithTheReason()
    {
        await using var rig = new AgentRig();
        rig.ReplyWithStatus(HttpStatusCode.InternalServerError, "{\"error\":\"overloaded\"}");

        var run = await rig.Get<AgentRunner>().RunAsync(AgentRig.WholeHomeAgent("get_states"), "Test run", false, CancellationToken.None);

        Assert.Equal(AgentRunStatus.Failed, run.Status);
        Assert.Contains("status 500", run.Problem!);
        Assert.Empty(run.Steps);
    }

    [Fact]
    public async Task AFailedRun_KeepsTheStepsItTookBeforeTheFailure()
    {
        await using var rig = new AgentRig();
        rig.SetEntity(Heater, "on");
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(
            (HttpStatusCode.OK, FakeLlm.ToolReply(null, 1, 1, ("call_1", "get_states", $"{{\"entityIds\":[\"{Heater}\"]}}"))),
            (HttpStatusCode.InternalServerError, "{}"));

        var run = await rig.Get<AgentRunner>().RunAsync(AgentRig.WholeHomeAgent("get_states"), "Test run", false, CancellationToken.None);

        Assert.Equal(AgentRunStatus.Failed, run.Status);
        Assert.Single(run.Steps);
    }

    [Fact]
    public async Task AModelThatCannotCallTools_GivesAFailedRunWithTheReason()
    {
        await using var rig = new AgentRig();
        rig.ReplyWithStatus(HttpStatusCode.BadRequest, "{\"error\":\"tools are not supported by this model\"}");

        var run = await rig.Get<AgentRunner>().RunAsync(AgentRig.WholeHomeAgent("get_states"), "Test run", false, CancellationToken.None);

        Assert.Equal(AgentRunStatus.Failed, run.Status);
        Assert.StartsWith(ToolsNotSupportedException.NotSupportedMessage, run.Problem);
    }

    [Fact]
    public async Task AnAiThatTakesTooLong_GivesAFailedRun()
    {
        await using var rig = new AgentRig();
        await rig.App.UseDefaultProviderTimeoutAsync(5);
        rig.App.LlmHandler.NeverAnswers = true;

        var run = await rig.Get<AgentRunner>().RunAsync(AgentRig.WholeHomeAgent("get_states"), "Test run", false, CancellationToken.None);

        Assert.Equal(AgentRunStatus.Failed, run.Status);
        Assert.Equal("The AI took too long to answer.", run.Problem);
    }

    [Fact]
    public async Task WithNoModelSetUp_TheRunFailsWithTheDraftingMessage()
    {
        await using var rig = new AgentRig();
        var providers = rig.Get<ProviderStore>();
        var data = await providers.LoadAsync();
        await providers.DeleteModelAsync(data.Models.Single().Id);

        var run = await rig.Get<AgentRunner>().RunAsync(AgentRig.WholeHomeAgent("get_states"), "Test run", false, CancellationToken.None);

        Assert.Equal(AgentRunStatus.Failed, run.Status);
        Assert.Equal(NoAiProviderException.NotSetUpMessage, run.Problem);
        Assert.Empty(rig.App.LlmHandler.Calls);
    }

    [Fact]
    public async Task AnAgentsOwnModelThatIsGone_GivesAFailedRun()
    {
        await using var rig = new AgentRig();
        var agent = AgentRig.WholeHomeAgent("get_states");
        agent.ModelId = "gone0001";

        var run = await rig.Get<AgentRunner>().RunAsync(agent, "Test run", false, CancellationToken.None);

        Assert.Equal(AgentRunStatus.Failed, run.Status);
        Assert.Contains("no longer one of the AI models", run.Problem!);
    }

    [Fact]
    public async Task TheSystemPrompt_HasTheMissionTheTriggerTheTimeAndTheZone()
    {
        await using var rig = new AgentRig();
        rig.Replies(FakeLlm.ToolReply("Quiet.", 1, 1));
        var agent = AgentRig.WholeHomeAgent();

        await rig.Get<AgentRunner>().RunAsync(agent, "Scheduled 07:00", false, CancellationToken.None);

        var system = rig.LastRequest().GetProperty("messages")[0].GetProperty("content").GetString()!;
        Assert.Contains("You are an agent in a home run by Grubbling", system);
        Assert.Contains("Watch the sauna heater and say if it behaves strangely.", system);
        Assert.Contains("Started by: Scheduled 07:00", system);
        Assert.Contains("Now: 2026-11-06 06:30 Friday", system);
        Assert.Contains("Home time zone: Europe/Stockholm", system);
    }

    [Fact]
    public async Task OnlyTheToolsOfTheAgentAreSentToTheModel()
    {
        await using var rig = new AgentRig();
        rig.Replies(FakeLlm.ToolReply("Quiet.", 1, 1));

        await rig.Get<AgentRunner>().RunAsync(AgentRig.WholeHomeAgent("get_states", "write_note"), "Test run", false, CancellationToken.None);

        var names = rig.LastRequest().GetProperty("tools").EnumerateArray()
            .Select(tool => tool.GetProperty("function").GetProperty("name").GetString()!)
            .ToList();
        // The agent's own two tools, and the two that every agent has (remember and ask_user). Nothing else is sent.
        Assert.Equal(["get_states", "write_note", "remember", "ask_user"], names);
    }

    [Fact]
    public async Task ATestRun_WritesNoNoteInTheLog()
    {
        await using var rig = new AgentRig();
        rig.Replies(
            FakeLlm.ToolReply(null, 1, 1, ("call_1", "write_note", "{\"text\":\"Hello from the test\"}")),
            FakeLlm.ToolReply("Noted.", 1, 1));

        var run = await rig.Get<AgentRunner>().RunAsync(AgentRig.WholeHomeAgent("write_note"), "Test run", true, CancellationToken.None);

        var step = Assert.Single(run.Steps);
        Assert.Contains("Hello from the test", step.Arguments);
        Assert.Equal("{\"ok\":true,\"testRun\":true}", step.Answer);
        var entries = await rig.Get<ActionLog>().ListAsync(100);
        Assert.DoesNotContain(entries, entry => entry.Kind == LogKinds.AgentNote);
    }

    [Fact]
    public async Task AToolAnswerIsCutToSixThousandForTheModel_AndTheStepKeepsTwoThousand()
    {
        await using var rig = new AgentRig();
        for (var index = 0; index < 50; index++)
        {
            rig.SetEntity($"sensor.long_{index:00}", "1", null, ("friendly_name", new string('x', 200)));
        }

        rig.Replies(
            FakeLlm.ToolReply(null, 1, 1, ("call_1", "find_entities", "{\"query\":\"long\"}")),
            FakeLlm.ToolReply("Many sensors.", 1, 1));

        var run = await rig.Get<AgentRunner>().RunAsync(AgentRig.WholeHomeAgent("find_entities"), "Test run", true, CancellationToken.None);

        var sent = rig.LastRequest().GetProperty("messages").EnumerateArray().Single(message => message.GetProperty("role").GetString() == "tool");
        var toModel = sent.GetProperty("content").GetString()!;
        Assert.EndsWith("(cut)", toModel);
        Assert.Equal(AgentLoop.ToolAnswerLimit + AgentFormat.CutMark.Length, toModel.Length);

        var step = Assert.Single(run.Steps);
        Assert.Equal(AgentLoop.StepAnswerLimit + AgentFormat.CutMark.Length, step.Answer.Length);
    }

    [Fact]
    public async Task ASummaryIsCutToTwoThousand()
    {
        await using var rig = new AgentRig();
        rig.Replies(FakeLlm.ToolReply(new string('s', 2500), 1, 1));

        var run = await rig.Get<AgentRunner>().RunAsync(AgentRig.WholeHomeAgent(), "Test run", false, CancellationToken.None);

        Assert.Equal(AgentRunner.SummaryLimit + AgentFormat.CutMark.Length, run.Summary.Length);
    }

    [Fact]
    public async Task EveryRun_IsSavedToTheRunLog()
    {
        await using var rig = new AgentRig();
        rig.Replies(FakeLlm.ToolReply("Quiet.", 1, 1));
        var agent = AgentRig.WholeHomeAgent();

        var run = await rig.Get<AgentRunner>().RunAsync(agent, "Test run", true, CancellationToken.None);

        var saved = await rig.Get<AgentRunStore>().GetAsync(agent.Id, run.Id);
        Assert.NotNull(saved);
        Assert.Equal("Quiet.", saved.Summary);
        Assert.True(saved.TestRun);
        Assert.Equal("Sauna watch", saved.AgentName);
    }

    [Fact]
    public async Task AReplyWithNoTextAndNoCalls_IsAFailedRun()
    {
        await using var rig = new AgentRig();
        rig.Replies(FakeLlm.ToolReply(null, 1, 1));

        var run = await rig.Get<AgentRunner>().RunAsync(AgentRig.WholeHomeAgent(), "Test run", false, CancellationToken.None);

        Assert.Equal(AgentRunStatus.Failed, run.Status);
        Assert.Equal("The LLM reply has no message content.", run.Problem);
    }
}
