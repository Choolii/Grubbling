using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Rules;

public sealed class RuleChecksTests
{
    [Theory]
    [InlineData("moonrise")]
    [InlineData("")]
    public void Check_ReportsUnknownTriggerType(string type)
    {
        var rule = RuleFixtures.ActionRule("switch.turn_on", "switch.floor_heat");
        rule.Trigger = new RuleTrigger { Type = type };

        var (problems, _) = CheckRule(rule);

        Assert.Contains("is not a trigger type", Assert.Single(problems));
    }

    [Theory]
    [InlineData("6:30")]
    [InlineData("24:00")]
    [InlineData("06:60")]
    [InlineData("")]
    public void Check_ReportsTimeTrigger_WhenTimeIsNotHHmm(string at)
    {
        var rule = RuleFixtures.ActionRule("switch.turn_on", "switch.floor_heat");
        rule.Trigger = new RuleTrigger { Type = RuleTypes.Time, At = at };

        var (problems, _) = CheckRule(rule);

        Assert.Contains("needs a time in HH:mm", Assert.Single(problems));
    }

    [Theory]
    [InlineData("00:00")]
    [InlineData("06:30")]
    [InlineData("23:59")]
    public void Check_AcceptsTimeTrigger_WhenTimeIsHHmm(string at)
    {
        var rule = RuleFixtures.ActionRule("switch.turn_on", "switch.floor_heat");
        rule.Trigger = new RuleTrigger { Type = RuleTypes.Time, At = at };

        var (problems, _) = CheckRule(rule);

        Assert.Empty(problems);
    }

    [Fact]
    public void Check_ReportsUnknownDayInTimeTrigger()
    {
        var rule = RuleFixtures.ActionRule("switch.turn_on", "switch.floor_heat");
        rule.Trigger = new RuleTrigger { Type = RuleTypes.Time, At = "06:30", Days = ["funday"] };

        var (problems, _) = CheckRule(rule);

        Assert.Contains("'funday' is not a day", Assert.Single(problems));
    }

    [Fact]
    public void Check_ReportsEmptyDayList_InTimeTrigger()
    {
        var rule = RuleFixtures.ActionRule("switch.turn_on", "switch.floor_heat");
        rule.Trigger = new RuleTrigger { Type = RuleTypes.Time, At = "06:30", Days = [] };

        var (problems, _) = CheckRule(rule);

        Assert.Contains("Pick at least one day", Assert.Single(problems));
    }

    [Fact]
    public void Check_ReportsStateTrigger_WithoutEntity()
    {
        var rule = RuleFixtures.ActionRule("switch.turn_on", "switch.floor_heat");
        rule.Trigger = new RuleTrigger { Type = RuleTypes.State, To = "on" };

        var (problems, _) = CheckRule(rule);

        Assert.Contains("The state trigger needs an entityId.", problems);
    }

    [Fact]
    public void Check_ReportsStateTrigger_OnUnknownEntity()
    {
        var rule = RuleFixtures.ActionRule("switch.turn_on", "switch.floor_heat");
        rule.Trigger = new RuleTrigger { Type = RuleTypes.State, EntityId = "switch.nope", To = "on" };

        var (problems, _) = CheckRule(rule);

        Assert.Contains("switch.nope is not a device in your home.", problems);
    }

    [Fact]
    public void Check_ReportsNumericTrigger_WithoutAboveOrBelow()
    {
        var rule = RuleFixtures.ActionRule("switch.turn_on", "switch.floor_heat");
        rule.Trigger = new RuleTrigger { Type = RuleTypes.Numeric, EntityId = "switch.water_heater" };

        var (problems, _) = CheckRule(rule);

        Assert.Contains("The numeric trigger needs above or below.", Assert.Single(problems));
    }

    [Fact]
    public void Check_AcceptsNumericTrigger_WithAboveOnly()
    {
        var rule = RuleFixtures.ActionRule("switch.turn_on", "switch.floor_heat");
        rule.Trigger = new RuleTrigger { Type = RuleTypes.Numeric, EntityId = "switch.water_heater", Above = 25m };

        var (problems, _) = CheckRule(rule);

        Assert.Empty(problems);
    }

    [Fact]
    public void Check_ReportsUnknownConditionType()
    {
        var rule = RuleFixtures.ActionRule("switch.turn_on", "switch.floor_heat");
        rule.Conditions = [new RuleCondition { Type = "weather" }];

        var (problems, _) = CheckRule(rule);

        Assert.Contains("'weather' is not a condition type", Assert.Single(problems));
    }

    [Fact]
    public void Check_ReportsStateCondition_WithoutIs()
    {
        var rule = RuleFixtures.ActionRule("switch.turn_on", "switch.floor_heat");
        rule.Conditions = [new RuleCondition { Type = RuleTypes.State, EntityId = "climate.heat_pump" }];

        var (problems, _) = CheckRule(rule);

        Assert.Contains("needs an 'is' state", Assert.Single(problems));
    }

    [Fact]
    public void Check_ReportsNumericCondition_WithoutAboveOrBelow()
    {
        var rule = RuleFixtures.ActionRule("switch.turn_on", "switch.floor_heat");
        rule.Conditions = [new RuleCondition { Type = RuleTypes.Numeric, EntityId = "switch.water_heater" }];

        var (problems, _) = CheckRule(rule);

        Assert.Contains("The numeric condition needs above or below.", Assert.Single(problems));
    }

    [Theory]
    [InlineData("", "18:00")]
    [InlineData("12:00", "1800")]
    [InlineData("12:00", "25:00")]
    public void Check_ReportsTimeBetweenCondition_WhenATimeIsNotHHmm(string after, string before)
    {
        var rule = RuleFixtures.ActionRule("switch.turn_on", "switch.floor_heat");
        rule.Conditions = [new RuleCondition { Type = RuleTypes.TimeBetween, After = after, Before = before }];

        var (problems, _) = CheckRule(rule);

        Assert.Contains("time_between condition needs after and before", Assert.Single(problems));
    }

    [Fact]
    public void Check_AcceptsTimeBetweenCondition_WithValidTimes()
    {
        var rule = RuleFixtures.ActionRule("switch.turn_on", "switch.floor_heat");
        rule.Conditions = [new RuleCondition { Type = RuleTypes.TimeBetween, After = "12:00", Before = "18:00" }];

        var (problems, _) = CheckRule(rule);

        Assert.Empty(problems);
    }

    [Fact]
    public void Check_ReportsRule_WithoutTrigger()
    {
        var rule = RuleFixtures.ActionRule("switch.turn_on", "switch.floor_heat");
        rule.Trigger = null;

        var (problems, _) = CheckRule(rule);

        Assert.Equal("The rule has no trigger.", Assert.Single(problems));
    }

    [Fact]
    public void Check_ReportsRule_WithoutActions()
    {
        var rule = RuleFixtures.ActionRule("switch.turn_on", "switch.floor_heat");
        rule.Actions = [];

        var (problems, _) = CheckRule(rule);

        Assert.Equal("The rule has no actions.", Assert.Single(problems));
    }

    [Fact]
    public void Check_WarnsWhenStateTriggerHasNoConditionsAndNoTo()
    {
        var rule = RuleFixtures.ActionRule("switch.turn_on", "switch.floor_heat");
        rule.Trigger = new RuleTrigger { Type = RuleTypes.State, EntityId = "switch.floor_heat" };

        var (problems, warnings) = CheckRule(rule);

        Assert.Empty(problems);
        Assert.Contains("every change of switch.floor_heat", Assert.Single(warnings));
    }

    [Fact]
    public void Check_DoesNotWarn_WhenStateTriggerHasTo()
    {
        var rule = RuleFixtures.ActionRule("switch.turn_on", "switch.floor_heat");
        rule.Trigger = new RuleTrigger { Type = RuleTypes.State, EntityId = "switch.floor_heat", To = "on" };

        var (_, warnings) = CheckRule(rule);

        Assert.Empty(warnings);
    }

    [Fact]
    public void Check_DoesNotWarn_WhenStateTriggerHasConditions()
    {
        var rule = RuleFixtures.ActionRule("switch.turn_on", "switch.floor_heat");
        rule.Trigger = new RuleTrigger { Type = RuleTypes.State, EntityId = "switch.floor_heat" };
        rule.Conditions = [new RuleCondition { Type = RuleTypes.State, EntityId = "climate.heat_pump", Is = "heat" }];

        var (_, warnings) = CheckRule(rule);

        Assert.Empty(warnings);
    }

    [Fact]
    public void Check_ReportsEmptyConditionEntry_WithoutThrowing()
    {
        var rule = RuleFixtures.ActionRule("switch.turn_on", "switch.floor_heat");
        rule.Conditions = [null!];

        var (problems, _) = CheckRule(rule);

        Assert.Equal("An empty condition entry was found.", Assert.Single(problems));
    }

    [Fact]
    public void Check_ReportsMissingTrigger_WithNullConditionsAndActions_WithoutThrowing()
    {
        var rule = new Rule { Trigger = null, Conditions = [null!], Actions = [null!] };

        var (problems, _) = CheckRule(rule);

        Assert.Contains("The rule has no trigger.", problems);
        Assert.Contains("An empty condition entry was found.", problems);
        Assert.Contains("An empty action entry was found.", problems);
    }

    // Each of these would be written to Home Assistant differently from what it means, so the validator refuses them.

    [Fact]
    public void Check_RefusesTimeBetween_WhenAfterAndBeforeAreTheSameTime()
    {
        var rule = RuleFixtures.ActionRule("switch.turn_on", "switch.floor_heat");
        rule.Conditions = [new RuleCondition { Type = RuleTypes.TimeBetween, After = "06:00", Before = "06:00" }];

        var (problems, _) = CheckRule(rule);

        Assert.Contains("two different times", Assert.Single(problems));
    }

    [Fact]
    public void Check_AcceptsTimeBetween_AcrossMidnight()
    {
        var rule = RuleFixtures.ActionRule("switch.turn_on", "switch.floor_heat");
        rule.Conditions = [new RuleCondition { Type = RuleTypes.TimeBetween, After = "22:00", Before = "06:00" }];

        var (problems, _) = CheckRule(rule);

        Assert.Empty(problems);
    }

    [Fact]
    public void Check_RefusesDays_OnAStateTrigger()
    {
        var rule = RuleFixtures.ActionRule("switch.turn_on", "switch.floor_heat");
        rule.Trigger = new RuleTrigger { Type = RuleTypes.State, EntityId = "switch.floor_heat", Days = ["mon"] };

        var (problems, _) = CheckRule(rule);

        Assert.Contains("Days only work with a time, sunrise or sunset trigger. Remove the days, or use one of those.", problems);
    }

    [Fact]
    public void Check_RefusesNumericLimits_WhenAboveIsHigherThanBelow()
    {
        var rule = RuleFixtures.ActionRule("switch.turn_on", "switch.floor_heat");
        rule.Trigger = new RuleTrigger { Type = RuleTypes.Numeric, EntityId = "switch.water_heater", Above = 25, Below = 20 };

        var (problems, _) = CheckRule(rule);

        Assert.Contains("could never hold", Assert.Single(problems));
    }

    [Fact]
    public void Check_AcceptsNumericLimits_WhenAboveIsLowerThanBelow()
    {
        var rule = RuleFixtures.ActionRule("switch.turn_on", "switch.floor_heat");
        rule.Trigger = new RuleTrigger { Type = RuleTypes.Numeric, EntityId = "switch.water_heater", Above = 18, Below = 22 };

        var (problems, _) = CheckRule(rule);

        Assert.Empty(problems);
    }

    static (List<string> Problems, List<string> Warnings) CheckRule(Rule rule)
    {
        return RuleFixtures.Check(RuleFixtures.RuleInstruction(rule));
    }
}
