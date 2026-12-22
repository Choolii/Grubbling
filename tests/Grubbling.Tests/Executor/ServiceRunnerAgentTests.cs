using Grubbling.Agents;
using Grubbling.Executor;
using Grubbling.HomeModel;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Executor;

// ServiceRunner with an agent's call: the agent must be active, the log names the agent, and every other check still applies.
public sealed class ServiceRunnerAgentTests
{
    const string AgentId = "sauna1";

    [Fact]
    public async Task AnAgentsCall_RunsWhileTheAgentIsActive_AndLogsItsNameAndReason()
    {
        using var folder = new TempDirectory();
        var rig = new ExecutorRig(folder);
        await rig.Agents.SaveAsync(new Agent { Id = AgentId, Name = "Sauna watch", Status = AgentStatus.Active });

        var outcome = await rig.Runner.RunAsync(AgentRequest(), CancellationToken.None);

        Assert.Equal(ActionOutcome.Ran, outcome);
        Assert.Equal(["POST /api/services/switch/turn_on"], rig.ServiceCalls());
        var entry = Assert.Single(await rig.Log.ListAsync(10));
        Assert.Equal(LogKinds.Ran, entry.Kind);
        Assert.Equal(AgentId, entry.AgentId);
        Assert.Equal("Sauna watch", entry.AgentName);
        Assert.Null(entry.InstructionId);
        Assert.Equal("Sauna watch: Floor heat before the shower", entry.Message);
    }

    [Fact]
    public async Task RunWithReason_GivesTheSameLineThatTheLogKept()
    {
        using var folder = new TempDirectory();
        var rig = new ExecutorRig(folder);
        await rig.Agents.SaveAsync(new Agent { Id = AgentId, Name = "Sauna watch", Status = AgentStatus.Active });

        var result = await rig.Runner.RunWithReasonAsync(AgentRequest(), CancellationToken.None);

        var entry = Assert.Single(await rig.Log.ListAsync(10));
        Assert.Equal(ActionOutcome.Ran, result.Outcome);
        Assert.Equal(entry.Message, result.Why);
    }

    [Fact]
    public async Task APausedAgent_IsRefused_AndNothingIsCalled()
    {
        using var folder = new TempDirectory();
        var rig = new ExecutorRig(folder);
        await rig.Agents.SaveAsync(new Agent { Id = AgentId, Name = "Sauna watch", Status = AgentStatus.Paused });

        var outcome = await rig.Runner.RunAsync(AgentRequest(), CancellationToken.None);

        Assert.Equal(ActionOutcome.Skipped, outcome);
        Assert.Empty(rig.ServiceCalls());
        var entry = Assert.Single(await rig.Log.ListAsync(10));
        Assert.Equal("Skipped switch.turn_on on switch.floor_heat: the agent is no longer active.", entry.Message);
    }

    [Fact]
    public async Task AnAgentThatIsGone_IsRefused()
    {
        using var folder = new TempDirectory();
        var rig = new ExecutorRig(folder);

        var outcome = await rig.Runner.RunAsync(AgentRequest(), CancellationToken.None);

        Assert.Equal(ActionOutcome.Skipped, outcome);
        Assert.Empty(rig.ServiceCalls());
    }

    // The agent's right does not bypass protection: a device the user protected is never switched, even for an active agent.
    [Fact]
    public async Task AProtectedDevice_IsStillRefused_ForAnActiveAgent()
    {
        using var folder = new TempDirectory();
        var rig = new ExecutorRig(folder);
        await rig.Agents.SaveAsync(new Agent { Id = AgentId, Name = "Sauna watch", Status = AgentStatus.Active });
        await rig.Homes.SaveProfileAsync(new DeviceProfile { EntityId = "switch.floor_heat", IsProtected = true });

        var outcome = await rig.Runner.RunAsync(AgentRequest(), CancellationToken.None);

        Assert.Equal(ActionOutcome.Skipped, outcome);
        Assert.Empty(rig.ServiceCalls());
        var entry = Assert.Single(await rig.Log.ListAsync(10));
        Assert.Equal("Floor heating is protected, so Grubbling did not switch it.", entry.Message);
    }

    // The device checks still run for an agent's call: a service the device cannot take is refused.
    [Fact]
    public async Task ADeviceCheck_StillApplies_ToAnAgentsCall()
    {
        using var folder = new TempDirectory();
        var rig = new ExecutorRig(folder);
        await rig.Agents.SaveAsync(new Agent { Id = AgentId, Name = "Sauna watch", Status = AgentStatus.Active });
        var request = AgentRequest() with { Service = "switch.set_temperature" };

        var outcome = await rig.Runner.RunAsync(request, CancellationToken.None);

        Assert.Equal(ActionOutcome.Skipped, outcome);
        Assert.Empty(rig.ServiceCalls());
    }

    static ActionRequest AgentRequest()
    {
        return new ActionRequest
        {
            InstructionId = string.Empty,
            AgentId = AgentId,
            Service = "switch.turn_on",
            EntityId = "switch.floor_heat",
            Reason = "Floor heat before the shower"
        };
    }
}
