using System.Text.Json;
using Grubbling.Checks;
using Grubbling.HomeAssistant;
using Grubbling.Rules;
using Xunit;

namespace Grubbling.Tests.Checks;

public sealed class RuleFollowThroughTests
{
    [Theory]
    [InlineData("switch.turn_on", "switch.floor_heat", "on")]
    [InlineData("switch.turn_off", "switch.floor_heat", "off")]
    [InlineData("light.turn_on", "light.kitchen", "on")]
    [InlineData("cover.open_cover", "cover.garage", "open")]
    [InlineData("cover.close_cover", "cover.garage", "closed")]
    public void ExpectedStateOf_IsTheStateTheServiceLeavesADeviceIn(string service, string entityId, string expected)
    {
        Assert.Equal(expected, RuleFollowThrough.ExpectedStateOf(service, entityId));
    }

    [Theory]
    [InlineData("climate.turn_on", "climate.bathroom")]
    [InlineData("water_heater.set_temperature", "water_heater.tank")]
    [InlineData("notify.mobile_app_phone", null)]
    [InlineData("switch.turn_on", null)]
    public void ExpectedStateOf_IsNull_ForACallThatIsNotJudged(string service, string? entityId)
    {
        Assert.Null(RuleFollowThrough.ExpectedStateOf(service, entityId));
    }

    [Fact]
    public void Judge_IsTrue_WhenTheDeviceIsWhereTheRuleLeftIt()
    {
        var judged = Judge("on", "on");

        Assert.Equal(true, judged.Followed);
        Assert.Equal("on", judged.Actual);
    }

    [Fact]
    public void Judge_IsFalse_WhenTheDeviceIsSomewhereElse()
    {
        var judged = Judge("on", "off");

        Assert.Equal(false, judged.Followed);
        Assert.Equal("off", judged.Actual);
    }

    [Fact]
    public void Judge_IsFalse_WhenTheDeviceIsUnavailable()
    {
        // An unavailable device did not follow. The state is kept, so the card can say what it reported.
        var judged = Judge("on", "unavailable");

        Assert.Equal(false, judged.Followed);
        Assert.Equal("unavailable", judged.Actual);
    }

    [Fact]
    public void Judge_LeavesTheCallUnjudged_WhenTheDeviceHasNoState()
    {
        var action = new RuleRunAction { Service = "switch.turn_on", EntityId = "switch.floor_heat", Expected = "on" };

        var judged = RuleFollowThrough.Judge([action], _ => null).Single();

        Assert.Null(judged.Followed);
        Assert.Null(judged.Actual);
    }

    [Fact]
    public void ExpectedActions_KeepsTheServiceEntityAndExpectedState_ForEachCall()
    {
        var actions = new List<RuleAction>
        {
            new() { Service = "switch.turn_on", EntityId = "switch.floor_heat" },
            new() { Service = "notify.mobile_app_phone", Data = new Dictionary<string, JsonElement>() }
        };

        var written = RuleFollowThrough.ExpectedActions(actions);

        Assert.Equal("on", written[0].Expected);
        Assert.Null(written[1].EntityId);
        Assert.Null(written[1].Expected);
    }

    static RuleRunAction Judge(string expected, string state)
    {
        var action = new RuleRunAction { Service = "switch.turn_on", EntityId = "switch.floor_heat", Expected = expected };
        var entity = new EntityState { EntityId = "switch.floor_heat", State = state };

        return RuleFollowThrough.Judge([action], _ => entity).Single();
    }
}
