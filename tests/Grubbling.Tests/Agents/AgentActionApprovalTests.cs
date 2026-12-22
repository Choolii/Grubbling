using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Grubbling.Agents;
using Grubbling.Executor;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Agents;

// The requests an agent makes for the user's approval, and the answers to them over HTTP: approve runs once, reject runs nothing,
// an answer after the time is up is refused, and a pause or a resume goes through the instruction service. The waiting requests
// also expire on the minute pass.
public sealed class AgentActionApprovalTests
{
    const string HeatJson = "{\"entityId\":\"climate.sauna\",\"service\":\"climate.set_temperature\",\"data\":{\"temperature\":21},\"reason\":\"Warm before the sauna\"}";

    const string SetTemperature = "POST /api/services/climate/set_temperature";

    [Fact]
    public async Task Approve_RunsTheCallOnce_EvenWhenClickedTwice()
    {
        await using var rig = LiveRig();
        var agent = Acting();
        await rig.SaveAgentAsync(agent);
        var id = await AskAsync(rig, agent, HeatJson);
        using var client = rig.App.CreateClient();

        var replies = await Task.WhenAll(client.PostAsync(PathOf(id, "approve"), null), client.PostAsync(PathOf(id, "approve"), null));

        Assert.Equal(new[] { 200, 409 }, replies.Select(reply => (int)reply.StatusCode).OrderBy(code => code));
        Assert.Equal(1, rig.App.HomeHandler.Calls.Count(call => call == SetTemperature));
        var stored = await rig.Get<AgentActionStore>().GetAsync(id);
        Assert.Equal(AgentActionStatus.Approved, stored!.Status);
        Assert.Equal("Sauna watch: Warm before the sauna", stored.Outcome);
    }

    [Fact]
    public async Task Approve_ReturnsTheOutcome_AndTheCallIsLogged()
    {
        await using var rig = LiveRig();
        var agent = Acting();
        await rig.SaveAgentAsync(agent);
        var id = await AskAsync(rig, agent, HeatJson);
        using var client = rig.App.CreateClient();

        var response = await client.PostAsync(PathOf(id, "approve"), null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Sauna watch: Warm before the sauna", body.GetProperty("outcome").GetString());
        var entry = Assert.Single(await rig.Get<ActionLog>().ListAsync(100), item => item.Kind == LogKinds.Ran);
        Assert.Equal(agent.Id, entry.AgentId);
    }

    // The user waited too long. Nothing runs, and the answer says so with a conflict.
    [Fact]
    public async Task AnAnswerAfterTheTimeIsUp_Gives409_AndNothingRuns()
    {
        await using var rig = LiveRig();
        var agent = Acting();
        await rig.SaveAgentAsync(agent);
        var id = await AskAsync(rig, agent, HeatJson);
        rig.Time.Now = rig.Time.Now.AddMinutes(31);
        using var client = rig.App.CreateClient();

        var response = await client.PostAsync(PathOf(id, "approve"), null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("This action has expired, so nothing was done.", body.GetProperty("error").GetString());
        Assert.DoesNotContain(rig.App.HomeHandler.Calls, call => call == SetTemperature);
        Assert.Equal(AgentActionStatus.Expired, (await rig.Get<AgentActionStore>().GetAsync(id))!.Status);
    }

    // The right may be taken away while the request waits. Approving then runs nothing, and the outcome says why.
    [Fact]
    public async Task TheRightWasRemovedMeanwhile_IsRefusedAsTheOutcome()
    {
        await using var rig = LiveRig();
        var agent = Acting();
        await rig.SaveAgentAsync(agent);
        var id = await AskAsync(rig, agent, HeatJson);
        agent.Actions = [];
        await rig.SaveAgentAsync(agent);
        using var client = rig.App.CreateClient();

        var response = await client.PostAsync(PathOf(id, "approve"), null);

        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Skipped climate.set_temperature on climate.sauna: the agent may no longer act on it.", body.GetProperty("outcome").GetString());
        Assert.DoesNotContain(rig.App.HomeHandler.Calls, call => call == SetTemperature);
        var entry = Assert.Single(await rig.Get<ActionLog>().ListAsync(100), item => item.Kind == LogKinds.Skipped);
        Assert.Equal(agent.Id, entry.AgentId);
    }

    [Fact]
    public async Task Reject_MarksIt_AndRunsNothing()
    {
        await using var rig = LiveRig();
        var agent = Acting();
        await rig.SaveAgentAsync(agent);
        var id = await AskAsync(rig, agent, HeatJson);
        using var client = rig.App.CreateClient();

        var rejected = await client.PostAsync(PathOf(id, "reject"), null);
        var approvedAfter = await client.PostAsync(PathOf(id, "approve"), null);
        var rejectedAgain = await client.PostAsync(PathOf(id, "reject"), null);

        Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, approvedAfter.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, rejectedAgain.StatusCode);
        Assert.Equal(AgentActionStatus.Rejected, (await rig.Get<AgentActionStore>().GetAsync(id))!.Status);
        Assert.DoesNotContain(rig.App.HomeHandler.Calls, call => call == SetTemperature);
    }

    [Fact]
    public async Task AnUnknownId_Gives404_ForApproveAndReject()
    {
        await using var rig = LiveRig();
        using var client = rig.App.CreateClient();

        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync(PathOf("nope1234", "approve"), null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync(PathOf("nope1234", "reject"), null)).StatusCode);
    }

    // The Home card lists what waits. A request whose time is up is not listed, even before the minute pass marks it.
    [Fact]
    public async Task TheWaitingList_ShowsWhatWaits_AndHidesWhatExpired()
    {
        await using var rig = LiveRig();
        var agent = Acting();
        await rig.SaveAgentAsync(agent);
        await AskAsync(rig, agent, HeatJson);
        using var client = rig.App.CreateClient();

        var waiting = await client.GetFromJsonAsync<JsonElement>("/api/agents/actions");
        var item = Assert.Single(waiting.EnumerateArray());
        Assert.Equal("Sauna watch", item.GetProperty("agentName").GetString());
        Assert.Equal("Sauna: set temperature to 21 °C", item.GetProperty("what").GetString());
        Assert.Equal("Warm before the sauna", item.GetProperty("reason").GetString());

        rig.Time.Now = rig.Time.Now.AddMinutes(31);
        var later = await client.GetFromJsonAsync<JsonElement>("/api/agents/actions");
        Assert.Empty(later.EnumerateArray());
    }

    // An agent has at most three requests waiting. A fourth is refused, so it cannot pile them up.
    [Fact]
    public async Task AnAgent_HasAtMostThreeWaiting()
    {
        await using var rig = LiveRig();
        var agent = Acting();
        await rig.SaveAgentAsync(agent);

        for (var asked = 0; asked < AgentActionStore.MaxPendingPerAgent; asked++)
        {
            await AskAsync(rig, agent, HeatJson);
        }

        var refused = await CallAsync(rig, agent, HeatJson);

        Assert.Equal("The agent already has 3 actions waiting for the user. Wait until the user has answered them.", refused.GetProperty("error").GetString());
        Assert.Equal(AgentActionStore.MaxPendingPerAgent, (await rig.Get<AgentActionStore>().ListPendingAsync()).Count);
    }

    // The pause is asked for, and only the approval pauses the instruction. The pause is written in the log under the agent.
    [Fact]
    public async Task Pause_IsAskedFor_AndApprovalPausesTheInstruction()
    {
        await using var rig = LiveRig();
        var instruction = new Instruction { Text = "Floor heat before the shower", Status = InstructionStatus.Active };
        await rig.Get<InstructionStore>().SaveAsync(instruction);
        var agent = WholeHomeAgent("pause_instruction");
        agent.Instructions = [instruction.Id];
        await rig.SaveAgentAsync(agent);

        var answer = await RunToolAsync(rig, "pause_instruction", agent, $"{{\"instructionId\":\"{instruction.Id}\",\"reason\":\"Away for the weekend\"}}");
        Assert.True(answer.GetProperty("askedTheUser").GetBoolean());
        Assert.Equal(InstructionStatus.Active, (await rig.Get<InstructionStore>().GetAsync(instruction.Id))!.Status);

        using var client = rig.App.CreateClient();
        var approved = await client.PostAsync(PathOf(answer.GetProperty("requestId").GetString()!, "approve"), null);

        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
        Assert.Equal(InstructionStatus.Paused, (await rig.Get<InstructionStore>().GetAsync(instruction.Id))!.Status);
        var entry = Assert.Single(await rig.Get<ActionLog>().ListAsync(100), item => item.Kind == LogKinds.Paused);
        Assert.Equal(instruction.Id, entry.InstructionId);
        Assert.Equal("Sauna watch: Away for the weekend", entry.Message);
    }

    [Fact]
    public async Task Resume_IsAskedFor_AndApprovalResumesTheInstruction()
    {
        await using var rig = LiveRig();
        // A rule is the kind of instruction that can be switched on again: its automation is written, and the device is there.
        rig.SetEntity("switch.floor_heat", "off");
        var instruction = new Instruction
        {
            Text = "Floor heat before the shower",
            Status = InstructionStatus.Paused,
            Rule = RuleFixtures.ActionRule("switch.turn_on", "switch.floor_heat")
        };
        await rig.Get<InstructionStore>().SaveAsync(instruction);
        var agent = WholeHomeAgent("resume_instruction");
        agent.Instructions = [instruction.Id];
        await rig.SaveAgentAsync(agent);
        var answer = await RunToolAsync(rig, "resume_instruction", agent, $"{{\"instructionId\":\"{instruction.Id}\",\"reason\":\"Back home\"}}");
        using var client = rig.App.CreateClient();

        var approved = await client.PostAsync(PathOf(answer.GetProperty("requestId").GetString()!, "approve"), null);

        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
        Assert.Equal(InstructionStatus.Active, (await rig.Get<InstructionStore>().GetAsync(instruction.Id))!.Status);
        Assert.Single(await rig.Get<ActionLog>().ListAsync(100), item => item.Kind == LogKinds.Resumed);
    }

    // The minute pass marks the waiting requests whose time is up. Nothing runs after that.
    [Fact]
    public async Task TheMinutePass_MarksExpiredRequests()
    {
        await using var rig = LiveRig();
        var agent = Acting();
        await rig.SaveAgentAsync(agent);
        var id = await AskAsync(rig, agent, HeatJson);
        rig.Time.Now = rig.Time.Now.AddMinutes(31);

        await rig.Get<AgentScheduler>().RunDueAsync(AgentRig.Zone, null, CancellationToken.None);

        Assert.Equal(AgentActionStatus.Expired, (await rig.Get<AgentActionStore>().GetAsync(id))!.Status);
    }

    [Fact]
    public async Task TheActServices_ListTheTableByDomain()
    {
        await using var rig = LiveRig();
        using var client = rig.App.CreateClient();

        var table = await client.GetFromJsonAsync<JsonElement>("/api/agents/act-services");

        Assert.Equal(["set_temperature", "set_hvac_mode", "turn_off"], table.GetProperty("climate").EnumerateArray().Select(item => item.GetString()));
        Assert.Equal(["open_cover", "close_cover"], table.GetProperty("cover").EnumerateArray().Select(item => item.GetString()));
    }

    // The rig with dry run off and the sauna reporting, so an approved call really goes to Home Assistant.
    static AgentRig LiveRig()
    {
        var rig = new AgentRig(changeSettings: settings => settings.DryRun = false);
        rig.SetEntity("climate.sauna", "heat", null, ("friendly_name", "Sauna"), ("temperature", 20));
        return rig;
    }

    static Agent WholeHomeAgent(params string[] tools)
    {
        return AgentRig.WholeHomeAgent(tools);
    }

    static Agent Acting()
    {
        var agent = AgentRig.WholeHomeAgent("call_service");
        agent.Actions = [new AgentActionRight { EntityId = "climate.sauna", Services = ["set_temperature"] }];
        return agent;
    }

    // Asks for the call the way the agent does, and returns the id of the request the answer names.
    static async Task<string> AskAsync(AgentRig rig, Agent agent, string argumentsJson)
    {
        var answer = await CallAsync(rig, agent, argumentsJson);
        return answer.GetProperty("requestId").GetString()!;
    }

    static async Task<JsonElement> CallAsync(AgentRig rig, Agent agent, string argumentsJson)
    {
        return await RunToolAsync(rig, "call_service", agent, argumentsJson);
    }

    static async Task<JsonElement> RunToolAsync(AgentRig rig, string tool, Agent agent, string argumentsJson)
    {
        using var arguments = JsonDocument.Parse(argumentsJson);
        var answer = await rig.Tool(tool).RunAsync(arguments.RootElement.Clone(), rig.Context(agent), CancellationToken.None);

        using var document = JsonDocument.Parse(answer);
        return document.RootElement.Clone();
    }

    static string PathOf(string id, string action)
    {
        return $"/api/agents/actions/{id}/{action}";
    }
}
