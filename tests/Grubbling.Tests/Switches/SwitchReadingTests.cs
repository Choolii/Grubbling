using Grubbling.Rules;
using Grubbling.Switches;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Switches;

// The pure parts of the switch record: how a state reads, which devices are watched, and how on-stretches pair up.
public sealed class SwitchReadingTests
{
    static readonly DateTimeOffset Start = new(2026, 11, 6, 9, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("on", "on")]
    [InlineData("heat", "on")]
    [InlineData("eco", "on")]
    [InlineData("off", "off")]
    [InlineData("idle", "off")]
    public void Of_ReadsAStateTheWayThePlannerDoes(string state, string expected)
    {
        Assert.Equal(expected, SwitchReading.Of(EntityStates.Create("switch.floor_heat", state)));
    }

    [Theory]
    [InlineData("unavailable")]
    [InlineData("unknown")]
    public void Of_IsNull_ForUnavailableAndUnknown(string state)
    {
        Assert.Null(SwitchReading.Of(EntityStates.Create("switch.floor_heat", state)));
    }

    [Fact]
    public void Of_IsNull_WhenThereIsNoState()
    {
        Assert.Null(SwitchReading.Of(null));
    }

    [Fact]
    public void MinutesOn_CountsFromTheNewestOn()
    {
        var history = new List<DeviceSwitch>
        {
            Item("switch.floor_heat", Start, "on"),
            Item("switch.floor_heat", Start.AddMinutes(30), "off"),
            Item("switch.floor_heat", Start.AddMinutes(60), "on")
        };

        Assert.Equal(45, SwitchRuns.MinutesOn(history, "switch.floor_heat", Start.AddMinutes(105)));
    }

    [Fact]
    public void MinutesOn_IsNull_WhenTheNewestSwitchIsNotAnOn()
    {
        var history = new List<DeviceSwitch> { Item("switch.floor_heat", Start, "off") };

        Assert.Null(SwitchRuns.MinutesOn(history, "switch.floor_heat", Start.AddMinutes(5)));
    }

    [Fact]
    public void Of_PairsEachOnWithTheOffThatEndedIt_AndSkipsAnOffWithNoOn()
    {
        var history = new List<DeviceSwitch>
        {
            Item("switch.floor_heat", Start.AddMinutes(-60), "off"),
            Item("switch.floor_heat", Start, "on"),
            Item("switch.floor_heat", Start.AddMinutes(120), "off") with { MinutesOn = 120 }
        };

        var run = Assert.Single(SwitchRuns.Of(history));
        Assert.Equal(120, run.Minutes);
        Assert.Equal(Start, run.OnUtc);
    }

    [Fact]
    public void Watched_ContainsTheGoalDevice_TheRuleTargets_AndALimitsDevice()
    {
        var instructions = new List<Instruction>
        {
            new() { Goal = new Goal { EntityId = "switch.water_heater", RunHours = 1m, ReadyBy = ["06:30"] } },
            new() { Rule = new Rule { Trigger = new RuleTrigger { Type = RuleTypes.Time, At = "06:30" }, Actions = [new RuleAction { Service = "switch.turn_on", EntityId = "switch.floor_heat" }] } },
            new() { Rule = new Rule { Trigger = new RuleTrigger { Type = RuleTypes.State, EntityId = "switch.garage_plug", To = "on", ForMinutes = 120 }, Actions = [new RuleAction { Service = "switch.turn_off", EntityId = "switch.garage_plug" }] } }
        };

        Assert.Equal(["switch.floor_heat", "switch.garage_plug", "switch.water_heater"], SwitchWatch.DevicesOf(instructions).Order());
    }

    [Fact]
    public void Watched_LeavesOutDevicesThatCannotBeSwitched()
    {
        var instructions = new List<Instruction>
        {
            new() { Rule = new Rule { Trigger = new RuleTrigger { Type = RuleTypes.State, EntityId = "binary_sensor.door", To = "on" }, Actions = [new RuleAction { Service = "cover.close_cover", EntityId = "cover.garage" }] } }
        };

        Assert.Empty(SwitchWatch.DevicesOf(instructions));
    }

    static DeviceSwitch Item(string entityId, DateTimeOffset time, string state)
    {
        return new DeviceSwitch
        {
            TimeUtc = time,
            EntityId = entityId,
            State = state,
            Cause = new SwitchCause(SwitchCauseKinds.Device, null, null)
        };
    }
}
