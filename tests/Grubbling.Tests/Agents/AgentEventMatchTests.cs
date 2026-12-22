using Grubbling.Agents;
using Grubbling.HomeAssistant;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Agents;

// The pure match: a change starts an event only when the state crosses into the condition.
public sealed class AgentEventMatchTests
{
    const string Sauna = "climate.sauna";

    [Fact]
    public void BecomingTheState_Matches()
    {
        Assert.True(AgentEventMatch.Crosses(To("heat"), Change("off", "heat")));
    }

    [Fact]
    public void StayingInTheState_DoesNotMatch()
    {
        Assert.False(AgentEventMatch.Crosses(To("heat"), Change("heat", "heat")));
    }

    [Fact]
    public void CrossingAbove_Matches()
    {
        Assert.True(AgentEventMatch.Crosses(Above(5m), Change("4", "6")));
    }

    [Fact]
    public void StayingAbove_DoesNotMatch()
    {
        Assert.False(AgentEventMatch.Crosses(Above(5m), Change("6", "7")));
    }

    [Fact]
    public void ExactlyOnTheLimit_IsNotAbove()
    {
        Assert.False(AgentEventMatch.Crosses(Above(5m), Change("4", "5")));
    }

    [Fact]
    public void CrossingBelow_Matches()
    {
        Assert.True(AgentEventMatch.Crosses(Below(3m), Change("4", "2")));
    }

    [Fact]
    public void Between_MatchesOnEnteringTheRange()
    {
        var between = Range(3m, 5m);

        Assert.True(AgentEventMatch.Crosses(between, Change("2", "4")));
        Assert.False(AgentEventMatch.Crosses(between, Change("4", "6")));
    }

    [Fact]
    public void AnyChange_Matches()
    {
        Assert.True(AgentEventMatch.Crosses(Any(), Change("off", "on")));
    }

    [Fact]
    public void AnAttributeOnlyChange_DoesNotMatch()
    {
        Assert.False(AgentEventMatch.Crosses(Any(), Change("on", "on")));
    }

    [Fact]
    public void ANumberFromAnUnavailableState_CountsAsNotMeetingTheLimit()
    {
        Assert.True(AgentEventMatch.Crosses(Above(5m), Change("unavailable", "6")));
        Assert.False(AgentEventMatch.Crosses(Above(5m), Change("6", "unavailable")));
    }

    [Fact]
    public void ARemovedEntity_DoesNotMatch()
    {
        var removed = new StateChange(Sauna, EntityStates.Create(Sauna, "heat"), null, "ctx");

        Assert.False(AgentEventMatch.Crosses(To("heat"), removed));
    }

    static AgentEvent To(string state)
    {
        return new AgentEvent { Kind = AgentEventKinds.State, EntityId = Sauna, To = state };
    }

    static AgentEvent Above(decimal limit)
    {
        return new AgentEvent { Kind = AgentEventKinds.State, EntityId = Sauna, Above = limit };
    }

    static AgentEvent Below(decimal limit)
    {
        return new AgentEvent { Kind = AgentEventKinds.State, EntityId = Sauna, Below = limit };
    }

    static AgentEvent Range(decimal above, decimal below)
    {
        return new AgentEvent { Kind = AgentEventKinds.State, EntityId = Sauna, Above = above, Below = below };
    }

    static AgentEvent Any()
    {
        return new AgentEvent { Kind = AgentEventKinds.State, EntityId = Sauna };
    }

    static StateChange Change(string? from, string to)
    {
        var old = from is null ? null : EntityStates.Create(Sauna, from);
        return new StateChange(Sauna, old, EntityStates.Create(Sauna, to), "ctx");
    }
}
