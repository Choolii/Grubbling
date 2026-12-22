using Grubbling.Agents;
using Grubbling.Executor;
using Grubbling.HomeModel;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Rules;

// An AI decision from the text to the switch, through the app: it is drafted, switched on, and run by its own agent. The device
// is only switched when the user allows agents to act on it.
public sealed class AiDecisionRunTests
{
    const string Switch = "switch.boiler";
    const string TurnOn = "POST /api/services/switch/turn_on";
    const string TurnOff = "POST /api/services/switch/turn_off";

    const string Draft = """{"kind":"ai_decision","summary":"Ask the AI about the boiler when new prices come.","aiDecision":{"trigger":"new_prices","entityId":"switch.boiler","services":["switch.turn_on"],"purpose":"Decide if the boiler should be on."}}""";

    [Fact]
    public async Task SwitchedOn_ItGetsAnAgent_WithOnlyItsDeviceAndServices()
    {
        await using var rig = LiveRig();

        var agent = await ActivateAsync(rig);

        Assert.Equal([Switch], agent.Scope.EntityIds);
        Assert.False(agent.Scope.WholeHome);
        Assert.Equal(["get_price_curve", "call_service"], agent.Tools);
        var right = Assert.Single(agent.Actions);
        Assert.Equal(Switch, right.EntityId);
        Assert.Equal(["turn_on"], right.Services);
        Assert.Equal("new_prices", Assert.Single(agent.Events).Event);
    }

    [Fact]
    public async Task Paused_ItsAgentIsGone()
    {
        await using var rig = LiveRig();
        await ActivateAsync(rig);
        var instruction = Assert.Single(await rig.Get<InstructionStore>().ListAsync());

        await rig.Get<InstructionService>().PauseAsync(instruction.Id);

        Assert.Empty(await rig.Get<AgentStore>().ListAsync());
    }

    [Fact]
    public async Task OnADeviceThatAllowsAgents_TheAiSwitchesIt()
    {
        await using var rig = LiveRig();
        var agent = await ActivateAsync(rig);
        await rig.Get<HomeStore>().SaveProfileAsync(new DeviceProfile { EntityId = Switch, AgentsMayAct = true });

        await RunAsync(rig, agent, "switch.turn_on");

        Assert.Contains(TurnOn, rig.App.HomeHandler.Calls);
    }

    [Fact]
    public async Task OnAnyOtherDevice_TheUserIsAskedFirst()
    {
        await using var rig = LiveRig();
        var agent = await ActivateAsync(rig);

        await RunAsync(rig, agent, "switch.turn_on");

        Assert.DoesNotContain(TurnOn, rig.App.HomeHandler.Calls);
        Assert.Single(await rig.Get<AgentActionStore>().ListPendingAsync());
    }

    [Fact]
    public async Task AServiceTheUserDidNotApprove_IsNeverCalled()
    {
        await using var rig = LiveRig();
        var agent = await ActivateAsync(rig);
        await rig.Get<HomeStore>().SaveProfileAsync(new DeviceProfile { EntityId = Switch, AgentsMayAct = true });

        await RunAsync(rig, agent, "switch.turn_off");

        Assert.DoesNotContain(TurnOff, rig.App.HomeHandler.Calls);
        Assert.Empty(await rig.Get<AgentActionStore>().ListPendingAsync());
    }

    static AgentRig LiveRig()
    {
        var rig = new AgentRig(changeSettings: settings => settings.DryRun = false);
        rig.SetEntity(Switch, "off", null, ("friendly_name", "Boiler"));
        return rig;
    }

    static async Task<Agent> ActivateAsync(AgentRig rig)
    {
        rig.Replies(FakeLlm.Completions(Draft));
        var service = rig.Get<InstructionService>();
        var created = await service.CreateAsync("Let the AI decide about the boiler when new prices come");
        var active = await service.ActivateAsync(created.Id);

        Assert.Equal(InstructionStatus.Active, active.Status);
        return Assert.Single(await rig.Get<AgentStore>().ListAsync());
    }

    // The model asks for the service once, and then sums up.
    static async Task RunAsync(AgentRig rig, Agent agent, string service)
    {
        var arguments = $$"""{"entityId":"{{Switch}}","service":"{{service}}","reason":"Cheap now"}""";
        rig.Replies(
            FakeLlm.ToolReply(null, 10, 5, ("call1", "call_service", arguments)),
            FakeLlm.ToolReply("Done.", 10, 5));

        await rig.Get<AgentRunner>().RunAsync(agent, "New prices came", false, default);
    }
}
