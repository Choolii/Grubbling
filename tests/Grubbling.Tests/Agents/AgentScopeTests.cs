using Grubbling.Agents;
using Xunit;

namespace Grubbling.Tests.Agents;

public sealed class AgentScopeTests
{
    [Fact]
    public void TheWholeHomeSeesEverything()
    {
        var context = Context(new AgentScope { WholeHome = true });

        Assert.True(context.Covers("switch.anything"));
    }

    [Fact]
    public void AnEntityNamedInTheScopeIsSeen()
    {
        var context = Context(new AgentScope { EntityIds = ["sensor.outdoor"] });

        Assert.True(context.Covers("sensor.outdoor"));
        Assert.False(context.Covers("sensor.indoor"));
    }

    [Fact]
    public void AnEntityInARoomInTheScopeIsSeen()
    {
        var context = Context(new AgentScope { Areas = ["Bathroom"] }, areas: ("switch.floor_heat", "Bathroom"));

        Assert.True(context.Covers("switch.floor_heat"));
    }

    [Fact]
    public void RoomNamesMatchWithoutCase()
    {
        var context = Context(new AgentScope { Areas = ["bathroom"] }, areas: ("switch.floor_heat", "Bathroom"));

        Assert.True(context.Covers("switch.floor_heat"));
    }

    [Fact]
    public void AnEntityInAnotherRoomIsNotSeen()
    {
        var context = Context(new AgentScope { Areas = ["Bathroom"] }, areas: ("switch.kitchen_light", "Kitchen"));

        Assert.False(context.Covers("switch.kitchen_light"));
    }

    [Fact]
    public void AnEntityWithNoRoomIsNotSeenThroughARoom()
    {
        var context = Context(new AgentScope { Areas = ["Bathroom"] });

        Assert.False(context.Covers("switch.garden"));
        Assert.Null(context.AreaOf("switch.garden"));
    }

    static AgentToolContext Context(AgentScope scope, params (string EntityId, string Area)[] areas)
    {
        var agent = new Agent { Name = "Watch", Mission = "Watch.", Scope = scope };
        return new AgentToolContext(agent, TimeZoneInfo.Utc, "run0001", false, areas.ToDictionary(item => item.EntityId, item => item.Area));
    }
}
