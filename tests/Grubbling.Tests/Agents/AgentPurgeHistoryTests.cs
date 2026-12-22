using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Grubbling.Agents;
using Grubbling.Executor;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Agents;

// An agent asks to clear the history of an entity it does not need to keep whole. The user always approves first, the rules are
// checked again on approval, and the recorder's purge is the one call that is not a device service.
public sealed class AgentPurgeHistoryTests
{
    const string Voltage = "sensor.plug_voltage";

    const string PurgeCall = "POST /api/services/recorder/purge_entities";

    const string AskJson = $$"""{"entityId":"{{Voltage}}","keepDays":7,"reason":"Its old history is a third of all writes."}""";

    [Fact]
    public async Task AsksFirst_AndInDryRunTheApprovalOnlyLogsIt()
    {
        await using var rig = HomeRig(dryRun: true);
        var agent = await SaveAgentAsync(rig);

        var answer = await RunToolAsync(rig, agent, AskJson);
        Assert.True(answer.GetProperty("askedTheUser").GetBoolean());
        Assert.DoesNotContain(PurgeCall, rig.App.HomeHandler.Calls);

        var outcome = await ApproveAsync(rig, answer);

        Assert.Equal($"Dry run: the history of {Voltage} older than 7 days would have been cleared.", outcome);
        var entry = Assert.Single(await rig.Get<ActionLog>().ListAsync(100), item => item.Kind == LogKinds.DryRun);
        Assert.Equal(Voltage, entry.EntityId);
        Assert.Equal(AgentActionServices.PurgeHistory, entry.Service);
        Assert.DoesNotContain(PurgeCall, rig.App.HomeHandler.Calls);
    }

    // Live, the purge goes to Home Assistant's recorder with the entity and the days to keep, and the outcome is logged as ran.
    [Fact]
    public async Task Live_CallsTheRecorderWithTheEntityAndKeepDays()
    {
        await using var rig = HomeRig(dryRun: false);
        var agent = await SaveAgentAsync(rig);
        var answer = await RunToolAsync(rig, agent, AskJson);

        var outcome = await ApproveAsync(rig, answer);

        Assert.StartsWith($"Cleared the history of {Voltage} older than 7 days.", outcome);
        var index = rig.App.HomeHandler.Calls.IndexOf(PurgeCall);
        Assert.True(index >= 0, "The recorder's purge was not called.");
        var body = JsonDocument.Parse(rig.App.HomeHandler.Bodies[index]).RootElement;
        Assert.Equal(Voltage, body.GetProperty("entity_id").GetString());
        Assert.Equal(7, body.GetProperty("keep_days").GetInt32());
        Assert.Single(await rig.Get<ActionLog>().ListAsync(100), item => item.Kind == LogKinds.Ran);
    }

    // Home Assistant refuses the purge. The failure is the outcome, and it is logged as failed.
    [Fact]
    public async Task Live_AFailureFromHomeAssistant_IsTheOutcome()
    {
        await using var rig = HomeRig(dryRun: false);
        rig.FailCall("/api/services/recorder/purge_entities");
        var agent = await SaveAgentAsync(rig);
        var answer = await RunToolAsync(rig, agent, AskJson);

        var outcome = await ApproveAsync(rig, answer);

        Assert.StartsWith($"Could not clear the history of {Voltage}:", outcome);
        Assert.Single(await rig.Get<ActionLog>().ListAsync(100), item => item.Kind == LogKinds.Failed);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(366)]
    public async Task RefusesKeepDays_OutsideTwoToAYear(int keepDays)
    {
        await using var rig = HomeRig(dryRun: true);
        var agent = await SaveAgentAsync(rig);

        var answer = await RunToolAsync(rig, agent, $$"""{"entityId":"{{Voltage}}","keepDays":{{keepDays}},"reason":"Too much."}""");

        Assert.Equal("keepDays must be a number of days from 2 to 365, such as 7.", answer.GetProperty("error").GetString());
        Assert.Empty(await rig.Get<AgentActionStore>().ListPendingAsync());
    }

    [Fact]
    public async Task RefusesWithoutKeepDays()
    {
        await using var rig = HomeRig(dryRun: true);
        var agent = await SaveAgentAsync(rig);

        var answer = await RunToolAsync(rig, agent, $$"""{"entityId":"{{Voltage}}","reason":"Too much."}""");

        Assert.Equal("keepDays must be a number of days from 2 to 365, such as 7.", answer.GetProperty("error").GetString());
    }

    [Fact]
    public async Task RefusesAnEntity_ThatAnInstructionUses()
    {
        await using var rig = HomeRig(dryRun: true);
        await SaveInstructionUsingVoltageAsync(rig);
        var agent = await SaveAgentAsync(rig);

        var answer = await RunToolAsync(rig, agent, AskJson);

        Assert.Equal(
            $"{Voltage} is needed. Used by the instruction \"Warn when the voltage drops\", so it stays on.",
            answer.GetProperty("error").GetString());
        Assert.Empty(await rig.Get<AgentActionStore>().ListPendingAsync());
    }

    // An instruction that came to use the entity while the request waited keeps its history, and nothing is cleared.
    [Fact]
    public async Task ChecksAgainOnApproval_AndSkipsWhenAnInstructionNowUsesIt()
    {
        await using var rig = HomeRig(dryRun: false);
        var agent = await SaveAgentAsync(rig);
        var answer = await RunToolAsync(rig, agent, AskJson);
        await SaveInstructionUsingVoltageAsync(rig);

        var outcome = await ApproveAsync(rig, answer);

        Assert.StartsWith($"Did not clear the history of {Voltage}:", outcome);
        Assert.Single(await rig.Get<ActionLog>().ListAsync(100), item => item.Kind == LogKinds.Skipped);
        Assert.DoesNotContain(PurgeCall, rig.App.HomeHandler.Calls);
    }

    // The same entity cannot be asked about again while the first request waits.
    [Fact]
    public async Task DoesNotAskAgain_WhileTheFirstRequestWaits()
    {
        await using var rig = HomeRig(dryRun: true);
        var agent = await SaveAgentAsync(rig);
        await RunToolAsync(rig, agent, AskJson);

        var again = await RunToolAsync(rig, agent, AskJson);

        Assert.Equal($"A request for {Voltage} is already waiting for the user.", again.GetProperty("error").GetString());
        Assert.Single(await rig.Get<AgentActionStore>().ListPendingAsync());
    }

    // After the user says no, the same entity is not asked about for 30 days, whichever agent asks.
    [Fact]
    public async Task DoesNotAskAgain_ForThirtyDaysAfterTheUserSaysNo()
    {
        await using var rig = HomeRig(dryRun: true);
        var agent = await SaveAgentAsync(rig);
        var answer = await RunToolAsync(rig, agent, AskJson);
        await RejectAsync(rig, answer);

        var again = await RunToolAsync(rig, agent, AskJson);
        Assert.Equal("The user said no to this on 2026-11-06, so do not ask again yet.", again.GetProperty("error").GetString());

        rig.Time.Now += TimeSpan.FromDays(31);
        var later = await RunToolAsync(rig, agent, AskJson);
        Assert.True(later.GetProperty("askedTheUser").GetBoolean());
    }

    static AgentRig HomeRig(bool dryRun)
    {
        var rig = new AgentRig(changeSettings: settings => settings.DryRun = dryRun);
        rig.SetEntity(Voltage, "230", null, ("device_class", "voltage"));
        return rig;
    }

    static async Task<Agent> SaveAgentAsync(AgentRig rig)
    {
        var agent = AgentRig.WholeHomeAgent(PurgeHistoryTool.ToolName);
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

    static async Task RejectAsync(AgentRig rig, JsonElement answer)
    {
        using var client = rig.App.CreateClient();
        var id = answer.GetProperty("requestId").GetString();
        var response = await client.PostAsync($"/api/agents/actions/{id}/reject", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    static async Task<JsonElement> RunToolAsync(AgentRig rig, Agent agent, string argumentsJson)
    {
        using var arguments = JsonDocument.Parse(argumentsJson);
        var answer = await rig.Tool(PurgeHistoryTool.ToolName).RunAsync(arguments.RootElement.Clone(), rig.Context(agent), CancellationToken.None);

        using var document = JsonDocument.Parse(answer);
        return document.RootElement.Clone();
    }
}
