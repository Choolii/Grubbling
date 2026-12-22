using System.Text.Json;
using Grubbling.Agents;
using Grubbling.Automations;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Rules;

// Rules that start at sunrise or sunset, and conditions joined with "or": what is accepted, and what Home Assistant gets.
public sealed class SunAndAnyTests
{
    [Theory]
    [InlineData(null, """[{"trigger":"sun","event":"sunset"}]""")]
    [InlineData(-90, """[{"trigger":"sun","event":"sunset","offset":"-01:30:00"}]""")]
    [InlineData(20, """[{"trigger":"sun","event":"sunset","offset":"00:20:00"}]""")]
    public void ASunsetTrigger_BecomesASunTrigger(int? offset, string expected)
    {
        var rule = SunRule(offset);

        Assert.Empty(Problems(rule));
        Assert.Equal(expected, Build(rule)["triggers"]!.ToJsonString());
    }

    [Fact]
    public void DaysOnASunTrigger_BecomeAWeekdayCondition()
    {
        var rule = SunRule(null);
        rule.Trigger!.Days = ["sat", "sun"];

        Assert.Empty(Problems(rule));
        Assert.Equal("""[{"condition":"time","weekday":["sat","sun"]}]""", Build(rule)["conditions"]!.ToJsonString());
    }

    [Fact]
    public void AnOffset_IsRefused_WhenItIsTooLong_OrOnAnotherTrigger()
    {
        var onTime = RuleFixtures.ActionRule("switch.turn_on", "switch.floor_heat");
        onTime.Trigger!.OffsetMinutes = 10;

        Assert.Contains("between -180 and 180", Assert.Single(Problems(SunRule(181))));
        Assert.Contains("only works with a sunrise or sunset", Assert.Single(Problems(onTime)));
    }

    [Fact]
    public void AnAnyCondition_BecomesAnOrCondition_AndAgentsSeeItsEntities()
    {
        var rule = AnyRule(State("switch.water_heater"), Night());

        Assert.Empty(Problems(rule));
        Assert.Equal(
            """[{"condition":"or","conditions":[{"condition":"state","entity_id":"switch.water_heater","state":"on"},{"condition":"time","after":"22:00:00","before":"06:00:00"}]}]""",
            Build(rule)["conditions"]!.ToJsonString());
        Assert.Contains("switch.water_heater", AgentEntities.OfInstruction(RuleFixtures.RuleInstruction(rule)));
    }

    [Fact]
    public void AnAnyCondition_NeedsTwoAlternatives_WithNoOtherAnyInside_AndChecksEachOne()
    {
        var nested = new RuleCondition { Type = RuleTypes.Any, AnyOf = [Night(), Night()] };

        Assert.Contains("at least two", Assert.Single(Problems(AnyRule(Night()))));
        Assert.Contains("can only hold", Assert.Single(Problems(AnyRule(Night(), nested))));
        Assert.Contains("switch.missing", Assert.Single(Problems(AnyRule(Night(), State("switch.missing")))));
    }

    [Fact]
    public void ThePreview_NamesEveryAlternative()
    {
        var instruction = RuleFixtures.RuleInstruction(AnyRule(State("switch.water_heater"), Night()));
        instruction.PreviewOnly = true;

        var json = AutomationBuilder.Build(instruction, dryRun: false).ToJsonString();

        Assert.Contains("One of these must hold: switch.water_heater must be on; Time must be between 22:00:00 and 06:00:00", json);
    }

    // The drafted JSON is read with the app's own settings, so the names in the prompt must match the model.
    [Fact]
    public void TheNamesInThePrompt_MatchTheModel()
    {
        const string json = """{"trigger":{"type":"sunset","offsetMinutes":-30},"conditions":[{"type":"any","anyOf":[{"type":"state"},{"type":"numeric"}]}]}""";

        var rule = JsonSerializer.Deserialize<Rule>(json, JsonSerializerOptions.Web)!;

        Assert.Equal(-30, rule.Trigger!.OffsetMinutes);
        Assert.Equal(2, rule.Conditions![0].AnyOf!.Count);
    }

    static Rule SunRule(int? offset)
    {
        var rule = RuleFixtures.ActionRule("switch.turn_on", "switch.floor_heat");
        rule.Trigger = new RuleTrigger { Type = RuleTypes.Sunset, OffsetMinutes = offset };
        return rule;
    }

    static Rule AnyRule(params RuleCondition[] alternatives)
    {
        var rule = RuleFixtures.ActionRule("switch.turn_on", "switch.floor_heat");
        rule.Conditions = [new RuleCondition { Type = RuleTypes.Any, AnyOf = alternatives.ToList() }];
        return rule;
    }

    static RuleCondition State(string entityId) => new() { Type = RuleTypes.State, EntityId = entityId, Is = "on" };

    static RuleCondition Night() => new() { Type = RuleTypes.TimeBetween, After = "22:00", Before = "06:00" };

    static List<string> Problems(Rule rule) => RuleFixtures.Check(RuleFixtures.RuleInstruction(rule)).Problems;

    static System.Text.Json.Nodes.JsonObject Build(Rule rule)
    {
        return AutomationBuilder.Build(RuleFixtures.RuleInstruction(rule), dryRun: false);
    }
}
