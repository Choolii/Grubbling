using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Grubbling.Agents;
using Grubbling.Executor;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Agents;

// An agent asks to disable an entity the home does not need. The user always approves first, and the rules are checked
// both when the agent asks and when the user approves.
public sealed class AgentDisableEntityTests
{
    const string Voltage = "sensor.plug_voltage";

    const string AskJson = $$"""{"entityId":"{{Voltage}}","reason":"It writes a third of all history and nothing uses it."}""";

    [Fact]
    public async Task AsksFirst_AndInDryRunTheApprovalOnlyLogsIt()
    {
        await using var rig = HomeRig();
        var agent = await SaveAgentAsync(rig);

        var answer = await RunToolAsync(rig, agent, AskJson);
        Assert.True(answer.GetProperty("askedTheUser").GetBoolean());

        var outcome = await ApproveAsync(rig, answer);

        Assert.StartsWith($"Dry run: {Voltage} would have been disabled.", outcome);
        var entry = Assert.Single(await rig.Get<ActionLog>().ListAsync(100), item => item.Kind == LogKinds.DryRun);
        Assert.Equal(Voltage, entry.EntityId);
        Assert.Equal(AgentActionServices.DisableEntity, entry.Service);
    }

    [Fact]
    public async Task RefusesAnEntity_ThatAnInstructionUses_EvenAsATrigger()
    {
        await using var rig = HomeRig();
        await SaveInstructionUsingVoltageAsync(rig);
        var agent = await SaveAgentAsync(rig);

        var answer = await RunToolAsync(rig, agent, AskJson);

        Assert.Equal(
            $"{Voltage} is needed. Used by the instruction \"Warn when the voltage drops\", so it stays on.",
            answer.GetProperty("error").GetString());
        Assert.Empty(await rig.Get<AgentActionStore>().ListPendingAsync());
    }

    [Fact]
    public async Task RefusesAnEntity_OutsideTheScope()
    {
        await using var rig = HomeRig();
        var agent = AgentRig.WholeHomeAgent(DisableEntityTool.ToolName);
        agent.Scope = new AgentScope { Areas = ["Bathroom"] };
        await rig.SaveAgentAsync(agent);

        var answer = await RunToolAsync(rig, agent, AskJson);

        Assert.Equal($"{Voltage} is not in this agent's scope.", answer.GetProperty("error").GetString());
    }

    [Fact]
    public async Task RefusesAnEntity_HomeAssistantDoesNotHave()
    {
        await using var rig = HomeRig();
        var agent = await SaveAgentAsync(rig);

        var answer = await RunToolAsync(rig, agent, """{"entityId":"sensor.gone","reason":"Not needed."}""");

        Assert.Equal("Home Assistant has no entity sensor.gone.", answer.GetProperty("error").GetString());
    }

    // An instruction that came to use the entity while the request waited keeps it on.
    [Fact]
    public async Task ChecksAgainOnApproval_AndSkipsWhenAnInstructionNowUsesIt()
    {
        await using var rig = HomeRig();
        var agent = await SaveAgentAsync(rig);
        var answer = await RunToolAsync(rig, agent, AskJson);
        await SaveInstructionUsingVoltageAsync(rig);

        var outcome = await ApproveAsync(rig, answer);

        Assert.StartsWith($"Did not disable {Voltage}:", outcome);
        Assert.Single(await rig.Get<ActionLog>().ListAsync(100), item => item.Kind == LogKinds.Skipped);
    }

    // Live, the socket to Home Assistant is used. The test home has none, so the failure is the outcome and is logged.
    [Fact]
    public async Task Live_AFailureToReachHomeAssistant_IsTheOutcome()
    {
        await using var rig = HomeRig(dryRun: false);
        var agent = await SaveAgentAsync(rig);
        var answer = await RunToolAsync(rig, agent, AskJson);

        var outcome = await ApproveAsync(rig, answer);

        Assert.StartsWith($"Could not disable {Voltage}:", outcome);
        Assert.Single(await rig.Get<ActionLog>().ListAsync(100), item => item.Kind == LogKinds.Failed);
    }

    // The same entity is not asked about again while the first request waits.
    [Fact]
    public async Task DoesNotAskAgain_WhileTheFirstRequestWaits()
    {
        await using var rig = HomeRig();
        var agent = await SaveAgentAsync(rig);
        await RunToolAsync(rig, agent, AskJson);

        var again = await RunToolAsync(rig, agent, AskJson);

        Assert.Equal($"A request for {Voltage} is already waiting for the user.", again.GetProperty("error").GetString());
        Assert.Single(await rig.Get<AgentActionStore>().ListPendingAsync());
    }

    // After the user says no, the entity is not asked about for 30 days.
    [Fact]
    public async Task DoesNotAskAgain_ForThirtyDaysAfterTheUserSaysNo()
    {
        await using var rig = HomeRig();
        var agent = await SaveAgentAsync(rig);
        var answer = await RunToolAsync(rig, agent, AskJson);
        using (var client = rig.App.CreateClient())
        {
            var response = await client.PostAsync($"/api/agents/actions/{answer.GetProperty("requestId").GetString()}/reject", null);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        var again = await RunToolAsync(rig, agent, AskJson);
        Assert.Equal("The user said no to this on 2026-11-06, so do not ask again yet.", again.GetProperty("error").GetString());

        rig.Time.Now += TimeSpan.FromDays(31);
        var later = await RunToolAsync(rig, agent, AskJson);
        Assert.True(later.GetProperty("askedTheUser").GetBoolean());
    }

    static AgentRig HomeRig(bool dryRun = true)
    {
        var rig = new AgentRig(changeSettings: settings => settings.DryRun = dryRun);
        rig.SetEntity(Voltage, "230", null, ("device_class", "voltage"));
        return rig;
    }

    static async Task<Agent> SaveAgentAsync(AgentRig rig)
    {
        var agent = AgentRig.WholeHomeAgent(DisableEntityTool.ToolName);
        await rig.SaveAgentAsync(agent);
        return agent;
    }

    static async Task SaveInstructionUsingVoltageAsync(AgentRig rig)
    {
        var instruction = new Instruction
        {
            Text = "Warn when the voltage drops",
            Status = InstructionStatus.Active,
            Rule = new Rule { Trigger = new RuleTrigger { Type = "state", EntityId = Voltage, Below = 200 } }
        };
        await rig.Get<InstructionStore>().SaveAsync(instruction);
    }

    static async Task<string> ApproveAsync(AgentRig rig, JsonElement answer)
    {
        using var client = rig.App.CreateClient();
        var id = answer.GetProperty("requestId").GetString();
        var response = await client.PostAsync($"/api/agents/actions/{id}/approve", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("outcome").GetString()!;
    }

    static async Task<JsonElement> RunToolAsync(AgentRig rig, Agent agent, string argumentsJson)
    {
        using var arguments = JsonDocument.Parse(argumentsJson);
        var answer = await rig.Tool(DisableEntityTool.ToolName).RunAsync(arguments.RootElement.Clone(), rig.Context(agent), CancellationToken.None);

        using var document = JsonDocument.Parse(answer);
        return document.RootElement.Clone();
    }
}
