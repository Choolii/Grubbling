using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Rules;

// A limit waits for a state to last, which is forMinutes on a trigger. These check the rules the validator puts on it.
public sealed class RuleForMinutesTests
{
    [Fact]
    public void Check_AcceptsAStateTriggerWithForMinutesAndTo()
    {
        var (problems, _) = CheckTrigger(new RuleTrigger { Type = RuleTypes.State, EntityId = "switch.floor_heat", To = "on", ForMinutes = 120 });

        Assert.Empty(problems);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1440)]
    public void Check_AcceptsTheShortestAndLongestWait(int minutes)
    {
        var (problems, _) = CheckTrigger(new RuleTrigger { Type = RuleTypes.State, EntityId = "switch.floor_heat", To = "on", ForMinutes = minutes });

        Assert.Empty(problems);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(1441)]
    public void Check_ReportsAWaitOutsideOneMinuteToOneDay(int minutes)
    {
        var (problems, _) = CheckTrigger(new RuleTrigger { Type = RuleTypes.State, EntityId = "switch.floor_heat", To = "on", ForMinutes = minutes });

        Assert.Contains("The trigger needs forMinutes between 1 and 1440.", Assert.Single(problems));
    }

    [Fact]
    public void Check_RefusesForMinutesOnATimeTrigger()
    {
        var (problems, _) = CheckTrigger(new RuleTrigger { Type = RuleTypes.Time, At = "06:30", ForMinutes = 30 });

        Assert.Contains("forMinutes only works with a state or numeric trigger.", Assert.Single(problems));
    }

    [Fact]
    public void Check_RequiresATo_OnAStateTriggerWithForMinutes()
    {
        // "Any change for 2 hours" would mean nothing, so the state must be named.
        var (problems, _) = CheckTrigger(new RuleTrigger { Type = RuleTypes.State, EntityId = "switch.floor_heat", ForMinutes = 120 });

        Assert.Contains("The state trigger needs a 'to' state when forMinutes is set, such as on.", Assert.Single(problems));
    }

    [Fact]
    public void Check_AcceptsForMinutesOnANumericTrigger()
    {
        var (problems, _) = CheckTrigger(new RuleTrigger { Type = RuleTypes.Numeric, EntityId = "switch.water_heater", Above = 25m, ForMinutes = 30 });

        Assert.Empty(problems);
    }

    [Fact]
    public void Check_RefusesDays_WhenThereAreSeveralTriggers()
    {
        var rule = RuleFixtures.ActionRule("switch.turn_off", "switch.floor_heat");
        rule.Trigger = null;
        rule.Triggers =
        [
            new RuleTrigger { Type = RuleTypes.Time, At = "06:30", Days = ["mon"] },
            new RuleTrigger { Type = RuleTypes.Time, At = "23:00" }
        ];

        var (problems, _) = RuleFixtures.Check(RuleFixtures.RuleInstruction(rule));

        Assert.Contains("Days only work when the rule has one time trigger.", Assert.Single(problems));
    }

    [Fact]
    public void Check_AcceptsSeveralTriggers_WithoutDays()
    {
        var rule = RuleFixtures.ActionRule("switch.turn_off", "switch.floor_heat");
        rule.Trigger = null;
        rule.Triggers =
        [
            new RuleTrigger { Type = RuleTypes.Time, At = "23:00" },
            new RuleTrigger { Type = RuleTypes.State, EntityId = "switch.floor_heat", To = "on" }
        ];

        var (problems, _) = RuleFixtures.Check(RuleFixtures.RuleInstruction(rule));

        Assert.Empty(problems);
    }

    [Fact]
    public void Check_RefusesATriggerBesideAListOfTriggers()
    {
        var rule = RuleFixtures.ActionRule("switch.turn_off", "switch.floor_heat");
        rule.Triggers = [new RuleTrigger { Type = RuleTypes.Time, At = "23:00" }];

        var (problems, _) = RuleFixtures.Check(RuleFixtures.RuleInstruction(rule));

        Assert.Contains("The rule has both a trigger and a list of triggers. Use one of them.", problems);
    }

    [Fact]
    public void Check_ReportsAnEmptyTriggerEntry_WithoutThrowing()
    {
        var rule = RuleFixtures.ActionRule("switch.turn_off", "switch.floor_heat");
        rule.Trigger = null;
        rule.Triggers = [null!, new RuleTrigger { Type = RuleTypes.Time, At = "23:00" }];

        var (problems, _) = RuleFixtures.Check(RuleFixtures.RuleInstruction(rule));

        Assert.Contains("An empty trigger entry was found.", problems);
    }

    static (List<string> Problems, List<string> Warnings) CheckTrigger(RuleTrigger trigger)
    {
        var rule = RuleFixtures.ActionRule("switch.turn_off", "switch.floor_heat");
        rule.Trigger = trigger;
        return RuleFixtures.Check(RuleFixtures.RuleInstruction(rule));
    }
}
