using System.Text.Json.Nodes;
using Grubbling.Automations;
using Grubbling.Rules;
using Xunit;

namespace Grubbling.Tests.Automations;

// The trigger wait of a limit, and the several triggers of a rule, as Home Assistant's 2024.10 syntax writes them.
public sealed class AutomationForTests
{
    [Fact]
    public void AStateTriggerWithForMinutes_WritesTheWaitAsHoursAndMinutes()
    {
        var automation = Build(new RuleTrigger { Type = RuleTypes.State, EntityId = "switch.garage_plug", To = "on", ForMinutes = 120 });

        var wait = Triggers(automation)[0]!["for"]!.AsObject();

        Assert.Equal(2, wait["hours"]!.GetValue<int>());
        Assert.Equal(0, wait["minutes"]!.GetValue<int>());
        Assert.Equal(0, wait["seconds"]!.GetValue<int>());
    }

    [Fact]
    public void AWaitOfNinetyMinutes_IsOneHourAndThirtyMinutes()
    {
        var automation = Build(new RuleTrigger { Type = RuleTypes.State, EntityId = "switch.garage_plug", To = "on", ForMinutes = 90 });

        var wait = Triggers(automation)[0]!["for"]!.AsObject();

        Assert.Equal(1, wait["hours"]!.GetValue<int>());
        Assert.Equal(30, wait["minutes"]!.GetValue<int>());
    }

    [Fact]
    public void ANumericTriggerWithForMinutes_WritesTheWaitToo()
    {
        var automation = Build(new RuleTrigger { Type = RuleTypes.Numeric, EntityId = "sensor.temperature", Above = 25m, ForMinutes = 30 });

        Assert.NotNull(Triggers(automation)[0]!["for"]);
    }

    [Fact]
    public void ATriggerWithoutForMinutes_HasNoWait()
    {
        var automation = Build(new RuleTrigger { Type = RuleTypes.State, EntityId = "switch.garage_plug", To = "on" });

        Assert.Null(Triggers(automation)[0]!["for"]);
    }

    [Fact]
    public void SeveralTriggers_AreEachWrittenAsATrigger()
    {
        var rule = new Rule
        {
            Triggers =
            [
                new RuleTrigger { Type = RuleTypes.Time, At = "23:00" },
                new RuleTrigger { Type = RuleTypes.State, EntityId = "switch.garage_plug", To = "on" }
            ],
            Actions = [new RuleAction { Service = "switch.turn_off", EntityId = "switch.garage_plug" }]
        };

        var automation = AutomationBuilder.Build(Instruction(rule), dryRun: false);

        Assert.Equal(["time", "state"], Triggers(automation).Select(trigger => trigger!["trigger"]!.GetValue<string>()));
    }

    [Fact]
    public void ASingleTriggerRule_StillWritesOneTrigger()
    {
        // A rule saved before the list existed keeps its single trigger, and writes it as a list of one.
        var automation = Build(new RuleTrigger { Type = RuleTypes.Time, At = "06:30" });

        Assert.Equal("06:30:00", Triggers(automation)[0]!["at"]!.GetValue<string>());
        Assert.Single(Triggers(automation));
    }

    [Fact]
    public void ASingleTimeTriggerWithDays_StillWritesTheWeekdayCondition()
    {
        var rule = new Rule { Trigger = new RuleTrigger { Type = RuleTypes.Time, At = "06:30", Days = ["sat"] }, Actions = [new RuleAction { Service = "switch.turn_on", EntityId = "switch.floor_heat" }] };

        var conditions = AutomationBuilder.Build(Instruction(rule), dryRun: false)["conditions"]!.AsArray();

        Assert.Equal("time", conditions[0]!["condition"]!.GetValue<string>());
        Assert.Equal("sat", conditions[0]!["weekday"]![0]!.GetValue<string>());
    }

    static JsonObject Build(RuleTrigger trigger)
    {
        var rule = new Rule
        {
            Trigger = trigger,
            Actions = [new RuleAction { Service = "switch.turn_off", EntityId = "switch.garage_plug" }]
        };

        return AutomationBuilder.Build(Instruction(rule), dryRun: false);
    }

    static JsonArray Triggers(JsonObject automation)
    {
        return automation["triggers"]!.AsArray();
    }

    static Instruction Instruction(Rule rule)
    {
        return new Instruction { Id = "abc12345", Summary = "Garage plug at most 2 h", Rule = rule };
    }
}
