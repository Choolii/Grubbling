using System.Text.Json;
using Grubbling.Expectations;
using Grubbling.HomeAssistant;
using Xunit;

namespace Grubbling.Tests.Expectations;

// What a device should show after each kind of call, and whether a state shows it.
public sealed class ExpectedStateTests
{
    [Fact]
    public void AModeCall_ExpectsTheMode()
    {
        var expected = ExpectedState.Of("climate.set_hvac_mode", "climate.ac", Data("""{"hvac_mode":"heat"}"""));

        Assert.Equal(new ExpectedState("climate.ac", "heat", null), expected);
        Assert.True(expected!.IsMetBy(State("climate.ac", "heat", "{}")));
        Assert.False(expected.IsMetBy(State("climate.ac", "off", "{}")));
    }

    [Fact]
    public void ASettingCall_ExpectsTheSetting()
    {
        var expected = ExpectedState.Of("climate.set_temperature", "climate.ac", Data("""{"temperature":22}"""));

        Assert.True(expected!.IsMetBy(State("climate.ac", "heat", """{"temperature":22.0}""")));
        Assert.False(expected.IsMetBy(State("climate.ac", "heat", """{"temperature":17}""")));
        Assert.Equal("17", expected.ShownBy(State("climate.ac", "heat", """{"temperature":17}""")));
    }

    [Fact]
    public void ANumber_ExpectsItsStateAsTheValue()
    {
        var expected = ExpectedState.Of("number.set_value", "number.offset", Data("""{"value":6}"""));

        Assert.True(expected!.IsMetBy(State("number.offset", "6.0", "{}")));
        Assert.False(expected.IsMetBy(State("number.offset", "3.0", "{}")));
    }

    [Fact]
    public void ASwitch_ExpectsOnOrOff()
    {
        Assert.Equal("on", ExpectedState.Of("switch.turn_on", "switch.plug", null)!.Mode);
        Assert.Equal("off", ExpectedState.Of("switch.turn_off", "switch.plug", null)!.Mode);
    }

    [Fact]
    public void ACallWithNothingToCheck_ExpectsNothing()
    {
        Assert.Null(ExpectedState.Of("notify.mobile_app", null, Data("""{"message":"Hi"}""")));
        Assert.Null(ExpectedState.Of("climate.set_hvac_mode", "climate.ac", null));
        Assert.Null(ExpectedState.Of("script.turn_on", "script.morning", null));
    }

    [Fact]
    public void AnUnknownState_IsNeitherMetNorMissed()
    {
        var expected = ExpectedState.Of("switch.turn_on", "switch.plug", null)!;

        Assert.Null(expected.IsMetBy(null));
    }

    static Dictionary<string, JsonElement> Data(string json)
    {
        return JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json)!;
    }

    static EntityState State(string entityId, string state, string attributes)
    {
        return new EntityState
        {
            EntityId = entityId,
            State = state,
            Attributes = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(attributes)!
        };
    }
}
