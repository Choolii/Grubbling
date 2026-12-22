using Grubbling.Agents;
using Xunit;

namespace Grubbling.Tests.Agents;

public sealed class AgentEventRulesTests
{
    static readonly HashSet<string> Tools = ["get_states"];

    static readonly HashSet<string> Models = ["model-a1"];

    [Fact]
    public void AnAgentWithNoEvents_IsFine()
    {
        Assert.Null(Problem(Valid()));
    }

    [Fact]
    public void ValidEvents_AreFine()
    {
        var agent = Valid();
        agent.Events =
        [
            State("sensor.sauna", to: "heat"),
            State("sensor.sauna", above: 5m),
            State("sensor.sauna", above: 3m, below: 5m, forMinutes: 10),
            new AgentEvent { Kind = AgentEventKinds.Automation, EntityId = "automation.ac_bastu" },
            new AgentEvent { Kind = AgentEventKinds.Grubbling, Event = GrubblingEventKinds.NewPrices }
        ];

        Assert.Null(Problem(agent));
    }

    [Fact]
    public void AtMostSixEvents()
    {
        var agent = Valid();
        agent.Events = Enumerable.Range(0, 7).Select(_ => State("sensor.sauna", to: "heat")).ToList();

        Assert.Equal("An agent has at most 6 events.", Problem(agent));
    }

    [Fact]
    public void ADeviceEventNeedsADevice()
    {
        var agent = Valid();
        agent.Events = [new AgentEvent { Kind = AgentEventKinds.State, To = "heat" }];

        Assert.Equal("Pick the device that the event is about.", Problem(agent));
    }

    [Fact]
    public void AnUnknownKind_IsRefused()
    {
        var agent = Valid();
        agent.Events = [new AgentEvent { Kind = "weather" }];

        Assert.Equal("'weather' is not a kind of event. Pick a device, an automation or a Grubbling event.", Problem(agent));
    }

    [Fact]
    public void ToAndAboveTogether_AreRefused()
    {
        var agent = Valid();
        agent.Events = [State("sensor.sauna", to: "heat", above: 5m)];

        Assert.Equal("A device event either becomes a state or goes above or below a number, not both.", Problem(agent));
    }

    [Fact]
    public void AboveMustBeBelowBelow_WhenBothAreSet()
    {
        var agent = Valid();
        agent.Events = [State("sensor.sauna", above: 5m, below: 3m)];

        Assert.Equal("'Goes above' must be lower than 'goes below', so the value lies between them.", Problem(agent));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(241)]
    public void ForMinutesIsBetween1And240(int minutes)
    {
        var agent = Valid();
        agent.Events = [State("binary_sensor.door", to: "on", forMinutes: minutes)];

        Assert.Equal("The wait is between 1 and 240 minutes.", Problem(agent));
    }

    [Fact]
    public void AWait_NeedsAStateThatHolds()
    {
        var agent = Valid();
        agent.Events = [State("binary_sensor.door", forMinutes: 10)];

        Assert.Equal("A wait needs a state that holds: becomes, goes above or goes below.", Problem(agent));
    }

    [Fact]
    public void AnEventOnAnEntityOutsideTheScope_AsksToAddIt()
    {
        var agent = Valid();
        agent.Scope = new AgentScope { EntityIds = ["sensor.other"] };
        agent.Events = [State("sensor.sauna", to: "heat")];

        Assert.Equal("Add sensor.sauna to what the agent may see.", Problem(agent));
    }

    [Fact]
    public void AnEventInsideARoomOfTheScope_IsFine()
    {
        var agent = Valid();
        agent.Scope = new AgentScope { Areas = ["Bastu"] };
        agent.Events = [State("sensor.sauna", to: "heat")];
        var areas = new Dictionary<string, string> { ["sensor.sauna"] = "Bastu" };

        Assert.Null(AgentRules.FindProblem(agent, Tools, Models, areas));
    }

    [Fact]
    public void AnAutomationIsNamedByItsEntityId()
    {
        var agent = Valid();
        agent.Events = [new AgentEvent { Kind = AgentEventKinds.Automation, EntityId = "ac_bastu" }];

        Assert.Equal("Name the automation by its entity id, such as automation.ac_bastu.", Problem(agent));
    }

    [Fact]
    public void AnAutomationEvent_HasOnlyItsEntityId()
    {
        var agent = Valid();
        agent.Events = [new AgentEvent { Kind = AgentEventKinds.Automation, EntityId = "automation.ac_bastu", To = "on" }];

        Assert.Equal("An automation event has only the automation's entity id.", Problem(agent));
    }

    [Fact]
    public void AGrubblingKind_MustBeKnown()
    {
        var agent = Valid();
        agent.Events = [new AgentEvent { Kind = AgentEventKinds.Grubbling, Event = "weather" }];

        Assert.Equal("'weather' is not a Grubbling event. Pick one from the list.", Problem(agent));
    }

    [Fact]
    public void AGrubblingEvent_HasNoDevice()
    {
        var agent = Valid();
        agent.Events = [new AgentEvent { Kind = AgentEventKinds.Grubbling, Event = GrubblingEventKinds.Outage, EntityId = "sensor.sauna" }];

        Assert.Equal("A Grubbling event has no device or numbers. Leave those empty.", Problem(agent));
    }

    [Fact]
    public void AnotherAgentFinished_NeedsTheAgentThatFinishes()
    {
        var agent = Valid();
        agent.Events = [new AgentEvent { Kind = AgentEventKinds.Grubbling, Event = GrubblingEventKinds.AgentDone }];

        Assert.Equal("Pick the agent whose finished run starts this one.", Problem(agent));
    }

    [Fact]
    public void AnAgentId_IsRefusedOnAGrubblingEventOfAnotherKind()
    {
        var agent = Valid();
        agent.Events = [new AgentEvent { Kind = AgentEventKinds.Grubbling, Event = GrubblingEventKinds.NewPrices, AgentId = "a1b2c3d4" }];

        Assert.Equal("Only 'Another agent finished a run' names an agent. Leave it empty.", Problem(agent));
    }

    [Fact]
    public void AnAgentId_IsRefusedOnADeviceEvent()
    {
        var agent = Valid();
        agent.Events = [new AgentEvent { Kind = AgentEventKinds.State, EntityId = "sensor.sauna", To = "heat", AgentId = "a1b2c3d4" }];

        Assert.Equal("Only 'Another agent finished a run' names an agent. Leave it empty.", Problem(agent));
    }

    [Fact]
    public void AnAgentId_IsRefusedOnAnAutomationEvent()
    {
        var agent = Valid();
        agent.Events = [new AgentEvent { Kind = AgentEventKinds.Automation, EntityId = "automation.ac_bastu", AgentId = "a1b2c3d4" }];

        Assert.Equal("Only 'Another agent finished a run' names an agent. Leave it empty.", Problem(agent));
    }

    [Fact]
    public void ANamedAgentThatIsGone_IsRefused()
    {
        var agent = Linked("Sauna watch", "gone");

        Assert.Equal("The agent that starts this one no longer exists. Pick another one.", Problem(agent));
    }

    [Fact]
    public void AnAgentThatNamesItself_IsRefused()
    {
        var agent = Valid();
        agent.Events = [AgentDone(agent.Id)];

        Assert.Equal("An agent cannot start itself. Pick another one.", Problem(agent));
    }

    [Fact]
    public void TwoAgentsThatStartEachOther_AreRefused()
    {
        var sauna = Valid();
        var fan = Valid();
        fan.Name = "Fan";
        fan.Events = [AgentDone(sauna.Id)];
        sauna.Events = [AgentDone(fan.Id)];

        Assert.Equal("These agents would start each other in a circle. Remove one of the links.", Problem(sauna, fan));
    }

    [Fact]
    public void AChainOfLinks_IsFine()
    {
        var last = Valid();
        last.Name = "Fan";
        var middle = Valid();
        middle.Events = [AgentDone(last.Id)];
        var first = Valid();
        first.Events = [AgentDone(middle.Id)];

        Assert.Null(Problem(first, middle, last));
    }

    static string? Problem(Agent agent, params Agent[] otherAgents)
    {
        return AgentRules.FindProblem(agent, Tools, Models, otherAgents: otherAgents);
    }

    static Agent Linked(string name, string startsAfterId)
    {
        var agent = Valid();
        agent.Name = name;
        agent.Events = [AgentDone(startsAfterId)];
        return agent;
    }

    static AgentEvent AgentDone(string agentId)
    {
        return new AgentEvent { Kind = AgentEventKinds.Grubbling, Event = GrubblingEventKinds.AgentDone, AgentId = agentId };
    }

    static Agent Valid()
    {
        return new Agent
        {
            Name = "Sauna watch",
            Mission = "Watch the sauna heater.",
            Scope = new AgentScope { WholeHome = true },
            Tools = ["get_states"]
        };
    }

    static AgentEvent State(string entityId, string? to = null, decimal? above = null, decimal? below = null, int? forMinutes = null)
    {
        return new AgentEvent
        {
            Kind = AgentEventKinds.State,
            EntityId = entityId,
            To = to,
            Above = above,
            Below = below,
            ForMinutes = forMinutes
        };
    }
}
