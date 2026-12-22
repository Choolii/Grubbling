using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Grubbling.Agents;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Agents;

// Grubbling itself in the chat: pinned first, answered like any agent, and the only one that may ask the other agents.
public sealed class MainAgentTests
{
    [Fact]
    public async Task TheChatList_StartsWithGrubbling()
    {
        await using var rig = new AgentRig();
        await rig.SaveAgentAsync(AgentRig.WholeHomeAgent());
        using var client = rig.App.CreateClient();

        var list = await client.GetFromJsonAsync<JsonElement>("/api/chats");

        Assert.Equal(2, list.GetArrayLength());
        Assert.Equal(MainAgent.Id, list[0].GetProperty("agentId").GetString());
        Assert.True(list[0].GetProperty("main").GetBoolean());
        Assert.False(list[1].GetProperty("main").GetBoolean());
    }

    [Fact]
    public async Task AMessageToGrubbling_IsAnsweredByItsChatRun()
    {
        await using var rig = new AgentRig();
        using var client = rig.App.CreateClient();
        rig.Replies(FakeLlm.ToolReply("The sauna was turned on by hand at 01:23.", 1, 1));

        var sent = await client.PostAsJsonAsync($"/api/agents/{MainAgent.Id}/messages", new { text = "What happened last night?" });
        var run = await rig.Get<AgentChatRuns>().RunAsync(MainAgent.Id, CancellationToken.None);

        Assert.Equal(HttpStatusCode.Accepted, sent.StatusCode);
        Assert.Equal(AgentRunStatus.Done, run!.Status);
        Assert.Contains("You are Grubbling", rig.App.LlmHandler.Body);
        var reply = (await rig.Get<AgentMessageStore>().ListAsync(MainAgent.Id)).Last();
        Assert.Equal("The sauna was turned on by hand at 01:23.", reply.Text);
    }

    [Fact]
    public void OnlyGrubbling_MayUseTheAskingTools()
    {
        var other = AgentRig.WholeHomeAgent(AskAgentTool.ToolName, GetAgentsTool.ToolName);

        Assert.False(AgentToolbox.Allows(other, AskAgentTool.ToolName));
        Assert.False(AgentToolbox.Allows(other, GetAgentsTool.ToolName));
        Assert.True(AgentToolbox.Allows(MainAgent.Build(), AskAgentTool.ToolName));
    }

    [Fact]
    public void ASavedAgent_CannotListTheAskingTools()
    {
        var agent = AgentRig.WholeHomeAgent(AskAgentTool.ToolName);
        var tools = new HashSet<string> { AskAgentTool.ToolName };

        var problem = AgentRules.FindProblem(agent, tools, new HashSet<string>());

        Assert.Contains("Only Grubbling itself may use 'ask_agent'", problem);
    }

    // The asked agent runs with its own mission, sees the question as what started it, and its summary is the answer.
    [Fact]
    public async Task AskAgent_RunsTheAgent_AndReturnsItsSummary()
    {
        await using var rig = new AgentRig();
        var sauna = AgentRig.WholeHomeAgent();
        await rig.SaveAgentAsync(sauna);
        rig.Replies(FakeLlm.ToolReply("The heater ran 03:00 to 05:00 and reached 60 °C.", 1, 1));

        var answer = await AskAsync(rig, MainAgent.Build(), sauna.Id, "Did the sauna heat last night?");

        Assert.Equal("The heater ran 03:00 to 05:00 and reached 60 °C.", answer.GetProperty("answer").GetString());
        Assert.Contains("Started by: Question from Grubbling: Did the sauna heat last night?", rig.App.LlmHandler.Body);
        Assert.False(rig.Get<AgentQueue>().IsBusy(sauna.Id));
    }

    [Fact]
    public async Task AskAgent_RefusesAnAgentThatIsRunning()
    {
        await using var rig = new AgentRig();
        var sauna = AgentRig.WholeHomeAgent();
        await rig.SaveAgentAsync(sauna);
        rig.Get<AgentQueue>().TryReserve(sauna.Id);

        var answer = await AskAsync(rig, MainAgent.Build(), sauna.Id, "Did the sauna heat?");

        Assert.Contains("is running right now", answer.GetProperty("error").GetString());
    }

    // Even when an agent is handed the tool, it is refused: an asked agent can never ask on.
    [Fact]
    public async Task AskAgent_RefusesAnyoneButGrubbling()
    {
        await using var rig = new AgentRig();
        var sauna = AgentRig.WholeHomeAgent();
        var other = AgentRig.WholeHomeAgent();
        await rig.SaveAgentAsync(sauna);

        var answer = await AskAsync(rig, other, sauna.Id, "Did the sauna heat?");

        Assert.Contains("Only Grubbling may ask", answer.GetProperty("error").GetString());
    }

    static async Task<JsonElement> AskAsync(AgentRig rig, Agent asker, string agentId, string question)
    {
        using var arguments = JsonDocument.Parse(JsonSerializer.Serialize(new { agentId, question }));
        var text = await rig.Tool(AskAgentTool.ToolName).RunAsync(arguments.RootElement.Clone(), rig.Context(asker), CancellationToken.None);
        using var answer = JsonDocument.Parse(text);
        return answer.RootElement.Clone();
    }
}
