using Grubbling.Agents;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Agents;

// The checks of an agent's act rights when it is saved: scope, the table, protection, the caps, the mode and the instructions.
public sealed class AgentActionRulesTests
{
    static readonly HashSet<string> Tools = ["get_states", "call_service", "pause_instruction", "resume_instruction"];

    static readonly HashSet<string> Models = ["model-a1"];

    [Fact]
    public void AValidActingAgent_HasNoProblem()
    {
        Assert.Null(Check(Acting()));
    }

    [Fact]
    public void ARightOutsideTheScope_IsRefused()
    {
        var agent = Acting();
        agent.Scope = new AgentScope { WholeHome = false, Areas = ["Bathroom"] };

        var problem = Check(agent, areas: new Dictionary<string, string> { ["switch.heater"] = "Kitchen" });

        Assert.Equal("switch.heater is not in the agent's scope. Pick a device it may see.", problem);
    }

    [Fact]
    public void ARightInsideAnAreaOfTheScope_IsFine()
    {
        var agent = Acting();
        agent.Scope = new AgentScope { WholeHome = false, Areas = ["Bathroom"] };

        Assert.Null(Check(agent, areas: new Dictionary<string, string> { ["switch.heater"] = "Bathroom" }));
    }

    [Fact]
    public void AProtectedDevice_CannotBeListed()
    {
        var problem = Check(Acting(), protectedIds: ["switch.heater"]);

        Assert.Equal("switch.heater is protected, so agents cannot act on it.", problem);
    }

    [Fact]
    public void ADomainOutsideTheTable_IsRefused()
    {
        var agent = Acting();
        agent.Actions = [new AgentActionRight { EntityId = "lock.front_door", Services = ["turn_on"] }];

        Assert.Equal(
            "Agents cannot act on lock.front_door. Pick a switch, light, fan, input boolean, climate, water heater or cover.",
            Check(agent));
    }

    [Fact]
    public void AServiceFromAnotherDomain_IsRefused()
    {
        var agent = Acting();
        agent.Actions = [new AgentActionRight { EntityId = "switch.heater", Services = ["set_temperature"] }];

        Assert.Equal("'set_temperature' is not a service for switch. Pick from the list.", Check(agent));
    }

    [Fact]
    public void ARightWithNoService_IsRefused()
    {
        var agent = Acting();
        agent.Actions = [new AgentActionRight { EntityId = "switch.heater", Services = [] }];

        Assert.Equal("Pick at least one service for switch.heater.", Check(agent));
    }

    [Fact]
    public void ARowWithNoDevice_IsRefused()
    {
        var agent = Acting();
        agent.Actions = [new AgentActionRight { EntityId = " ", Services = ["turn_on"] }];

        Assert.Equal("A row has no device. Pick one, or remove the row.", Check(agent));
    }

    [Fact]
    public void TheSameDeviceTwice_IsRefused()
    {
        var agent = Acting();
        agent.Actions.Add(new AgentActionRight { EntityId = "switch.heater", Services = ["turn_off"] });

        Assert.Equal("switch.heater is listed twice. Give each device one row.", Check(agent));
    }

    [Fact]
    public void TenDevices_AreFine_ButElevenAreNot()
    {
        var ten = Enumerable.Range(1, 10).Select(index => Right($"switch.plug_{index}")).ToList();
        var agent = Acting();
        agent.Actions = ten;
        Assert.Null(Check(agent));

        agent.Actions = [.. ten, Right("switch.plug_11")];
        Assert.Equal("An agent may act on at most 10 devices.", Check(agent));
    }

    [Fact]
    public void CallService_NeedsAtLeastOneRight()
    {
        var agent = Acting();
        agent.Actions = [];

        Assert.Equal("Pick at least one device and service the agent may use.", Check(agent));
    }

    [Fact]
    public void PauseWithoutInstructions_IsRefused()
    {
        var agent = new Agent
        {
            Name = "Sauna watch",
            Mission = "Watch the sauna.",
            Scope = new AgentScope { WholeHome = true },
            Tools = ["pause_instruction"]
        };

        Assert.Equal("Pick the instructions the agent may pause or resume.", Check(agent));
    }

    [Fact]
    public void AnInstructionThatDoesNotExist_IsRefused()
    {
        var agent = Acting();
        agent.Instructions = ["abc12345"];

        Assert.Equal("No instruction with id 'abc12345'. Pick from the list.", Check(agent, instructionIds: ["xyz98765"]));
    }

    [Fact]
    public void AnExistingInstruction_IsFine()
    {
        var agent = Acting();
        agent.Instructions = ["abc12345"];

        Assert.Null(Check(agent, instructionIds: ["abc12345"]));
    }

    [Fact]
    public void ElevenInstructions_AreRefused()
    {
        var ids = Enumerable.Range(1, 11).Select(index => $"id{index}").ToList();
        var agent = Acting();
        agent.Instructions = ids;

        Assert.Equal("An agent may pause or resume at most 10 instructions.", Check(agent, instructionIds: ids.ToArray()));
    }

    [Fact]
    public void AModeThatIsNotKnown_IsRefused()
    {
        var agent = Acting();
        agent.ActMode = "always";

        Assert.Equal("The way the agent acts must be ask first, or act directly.", Check(agent));
    }

    [Fact]
    public void ActDirectly_IsAFineMode()
    {
        var agent = Acting();
        agent.ActMode = AgentActModes.ActDirectly;

        Assert.Null(Check(agent));
    }

    [Fact]
    public void IsListed_NeedsTheRightDevice_TheRightDomain_AndAListedService()
    {
        var agent = Acting();

        Assert.True(AgentActionRules.IsListed(agent, "switch.heater", "switch.turn_on"));
        Assert.True(AgentActionRules.IsListed(agent, "switch.heater", "switch.turn_off"));
        Assert.False(AgentActionRules.IsListed(agent, "switch.heater", "light.turn_on"));
        Assert.False(AgentActionRules.IsListed(agent, "switch.heater", "switch.set_temperature"));
        Assert.False(AgentActionRules.IsListed(agent, "switch.kitchen", "switch.turn_on"));
    }

    // A service the table does not have, edited into the file by hand, is not allowed by a right.
    [Fact]
    public void IsListed_ReadsTheTableAgain_SoAHandEditedRightAllowsNothingNew()
    {
        var agent = Acting();
        agent.Actions = [new AgentActionRight { EntityId = "switch.heater", Services = ["turn_on", "reload"] }];

        Assert.True(AgentActionRules.IsListed(agent, "switch.heater", "switch.turn_on"));
        Assert.False(AgentActionRules.IsListed(agent, "switch.heater", "switch.reload"));
    }

    // Home Assistant takes a list of entities in one id. One right must never name two devices.
    [Theory]
    [InlineData("switch.heater,lock.front_door")]
    [InlineData("switch.heater ")]
    [InlineData("Switch.Heater")]
    [InlineData("switch.")]
    [InlineData("switch")]
    public void ADeviceIdThatIsNotOneDevice_IsRefused(string entityId)
    {
        var agent = Acting();
        agent.Actions = [Right(entityId)];

        Assert.Equal($"'{entityId}' is not a device id, such as switch.heater.", Check(agent));
    }

    static Agent Acting()
    {
        var agent = AgentRig.WholeHomeAgent("call_service");
        agent.Actions = [Right("switch.heater")];
        return agent;
    }

    static AgentActionRight Right(string entityId)
    {
        return new AgentActionRight { EntityId = entityId, Services = ["turn_on", "turn_off"] };
    }

    static string? Check(
        Agent agent,
        Dictionary<string, string>? areas = null,
        string[]? protectedIds = null,
        string[]? instructionIds = null)
    {
        return AgentRules.FindProblem(
            agent,
            Tools,
            Models,
            areas,
            protectedIds?.ToHashSet(),
            instructionIds?.ToHashSet());
    }
}
