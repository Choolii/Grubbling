using Grubbling.Rules;
using Xunit;

namespace Grubbling.Tests.Rules;

// A limit is a rule that waits, then turns its own device off. Found from the rule, so nothing is stored for it.
public sealed class RuleLimitTests
{
    [Fact]
    public void Of_FindsTheLimit_ForAWaitAndATurnOffOnTheSameDevice()
    {
        var limit = RuleLimit.Of(Limit("switch.garage_plug", 120, "switch.turn_off"));

        Assert.Equal(new RuleLimit("switch.garage_plug", 120), limit);
    }

    [Fact]
    public void Of_IsNull_WithoutAWait()
    {
        var rule = Limit("switch.garage_plug", 120, "switch.turn_off");
        rule.Trigger!.ForMinutes = null;

        Assert.Null(RuleLimit.Of(rule));
    }

    [Fact]
    public void Of_IsNull_WhenTheActionDoesNotTurnOff()
    {
        Assert.Null(RuleLimit.Of(Limit("switch.garage_plug", 120, "switch.turn_on")));
    }

    [Fact]
    public void Of_IsNull_WhenTheTurnOffIsForAnotherDevice()
    {
        Assert.Null(RuleLimit.Of(Limit("switch.garage_plug", 120, "switch.turn_off", actionEntityId: "switch.floor_heat")));
    }

    [Fact]
    public void Of_FindsALimit_InOneOfSeveralTriggers()
    {
        var rule = Limit("switch.garage_plug", 90, "switch.turn_off");
        rule.Triggers = [new RuleTrigger { Type = RuleTypes.Time, At = "23:00" }, rule.Trigger!];
        rule.Trigger = null;

        Assert.Equal(new RuleLimit("switch.garage_plug", 90), RuleLimit.Of(rule));
    }

    [Fact]
    public void AllTriggers_ReadsASingleTriggerAsAListOfOne()
    {
        var rule = new Rule { Trigger = new RuleTrigger { Type = RuleTypes.Time, At = "06:30" } };

        Assert.Equal("06:30", Assert.Single(rule.AllTriggers).At);
    }

    [Fact]
    public void AllTriggers_UsesTheListWhenItHasEntries()
    {
        var rule = new Rule
        {
            Trigger = new RuleTrigger { Type = RuleTypes.Time, At = "06:30" },
            Triggers = [new RuleTrigger { Type = RuleTypes.Time, At = "23:00" }, new RuleTrigger { Type = RuleTypes.Time, At = "07:00" }]
        };

        Assert.Equal(["23:00", "07:00"], rule.AllTriggers.Select(trigger => trigger.At));
    }

    [Fact]
    public void AllTriggers_IsEmpty_WhenNeitherIsSet()
    {
        Assert.Empty(new Rule().AllTriggers);
    }

    [Fact]
    public void Instruction_IsLimit_OnlyForALimitRule()
    {
        var limit = new Instruction { Rule = Limit("switch.garage_plug", 120, "switch.turn_off") };
        var plain = new Instruction { Rule = new Rule { Trigger = new RuleTrigger { Type = RuleTypes.Time, At = "06:30" } } };

        Assert.True(limit.IsLimit);
        Assert.False(plain.IsLimit);
    }

    // A state trigger that waits "minutes" on the device, then turns the action's device off.
    static Rule Limit(string entityId, int minutes, string service, string? actionEntityId = null)
    {
        return new Rule
        {
            Trigger = new RuleTrigger { Type = RuleTypes.State, EntityId = entityId, To = "on", ForMinutes = minutes },
            Actions = [new RuleAction { Service = service, EntityId = actionEntityId ?? entityId }]
        };
    }
}
