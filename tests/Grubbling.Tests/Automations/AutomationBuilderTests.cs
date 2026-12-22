using System.Text.Json;
using System.Text.Json.Nodes;
using Grubbling.Automations;
using Grubbling.Rules;
using Xunit;

namespace Grubbling.Tests.Automations;

public sealed class AutomationBuilderTests
{
    const string InstructionId = "abc12345";

    // The whole shape of the automation for a plain time rule. Home Assistant gets exactly this, so the snapshot is exact.
    const string TimeRuleSnapshot = """
        {"id":"grubbling_abc12345","alias":"Grubbling: Floor heat on at 06:30","description":"Managed by Grubbling. Change it in Grubbling, or edits here are flagged. Instruction abc12345.","mode":"single","triggers":[{"trigger":"time","at":"06:30:00"}],"conditions":[],"actions":[{"action":"switch.turn_on","target":{"entity_id":"switch.floor_heat"}}]}
        """;

    [Fact]
    public void Build_WritesTheWholeAutomation_ForATimeRuleWithOneAction()
    {
        var config = AutomationBuilder.Build(Instruction(TimeRule("06:30")), dryRun: false);

        Assert.Equal(TimeRuleSnapshot.Trim(), config.ToJsonString());
    }

    [Fact]
    public void Build_WithDays_PutsAWeekdayConditionFirst_AndKeepsTheRuleConditionsAfterIt()
    {
        var rule = TimeRule("06:30", "mon", "fri");
        rule.Conditions = [new RuleCondition { Type = RuleTypes.State, EntityId = "input_boolean.away", Is = "off" }];

        var config = AutomationBuilder.Build(Instruction(rule), dryRun: false);

        Assert.Equal(
            """[{"condition":"time","weekday":["mon","fri"]},{"condition":"state","entity_id":"input_boolean.away","state":"off"}]""",
            config["conditions"]!.ToJsonString());
    }

    [Fact]
    public void Build_StateTriggerWithTo_WritesTo_AndLeavesPlaceholdersOutOfFrom()
    {
        var rule = StateRule("switch.water_heater", to: "on");

        var trigger = Trigger(rule);

        Assert.Equal(
            """{"trigger":"state","entity_id":"switch.water_heater","not_from":["unavailable","unknown"],"to":"on"}""",
            trigger.ToJsonString());
    }

    [Fact]
    public void Build_StateTriggerWithoutTo_LeavesPlaceholdersOutOfBothSides()
    {
        // With no "to", any change counts, but a restart or a device coming back online does not.
        var rule = StateRule("switch.water_heater", to: null);

        var trigger = Trigger(rule);

        Assert.Equal(
            """{"trigger":"state","entity_id":"switch.water_heater","not_from":["unavailable","unknown"],"not_to":["unavailable","unknown"]}""",
            trigger.ToJsonString());
    }

    [Fact]
    public void Build_NumericTrigger_WritesTheLimitsThatAreSet()
    {
        var rule = new Rule
        {
            Trigger = new RuleTrigger { Type = RuleTypes.Numeric, EntityId = "sensor.temperature", Above = 20.5m },
            Actions = [new RuleAction { Service = "switch.turn_off", EntityId = "switch.floor_heat" }]
        };

        Assert.Equal(
            """{"trigger":"numeric_state","entity_id":"sensor.temperature","above":20.5}""",
            Trigger(rule).ToJsonString());
    }

    [Fact]
    public void Build_NumericTrigger_WritesBothLimits_WhenBothAreSet()
    {
        var rule = new Rule
        {
            Trigger = new RuleTrigger { Type = RuleTypes.Numeric, EntityId = "sensor.temperature", Above = 18, Below = 22 },
            Actions = [new RuleAction { Service = "switch.turn_off", EntityId = "switch.floor_heat" }]
        };

        Assert.Equal(
            """{"trigger":"numeric_state","entity_id":"sensor.temperature","above":18,"below":22}""",
            Trigger(rule).ToJsonString());
    }

    [Fact]
    public void Build_StateCondition_WritesTheStateAsItIs()
    {
        var rule = TimeRule("06:30");
        rule.Conditions = [new RuleCondition { Type = RuleTypes.State, EntityId = "switch.floor_heat", Is = "on" }];

        Assert.Equal(
            """{"condition":"state","entity_id":"switch.floor_heat","state":"on"}""",
            Condition(rule, 0));
    }

    [Fact]
    public void Build_NumericCondition_WritesTheLimits()
    {
        var rule = TimeRule("06:30");
        rule.Conditions = [new RuleCondition { Type = RuleTypes.Numeric, EntityId = "sensor.price", Below = 0.5m }];

        Assert.Equal(
            """{"condition":"numeric_state","entity_id":"sensor.price","below":0.5}""",
            Condition(rule, 0));
    }

    [Fact]
    public void Build_TimeBetween_WritesAfterAndBefore_AcrossMidnight()
    {
        // Home Assistant holds this from 22:00 until midnight and again from midnight until 06:00, so it is written as is.
        var rule = TimeRule("06:30");
        rule.Conditions = [new RuleCondition { Type = RuleTypes.TimeBetween, After = "22:00", Before = "06:00" }];

        Assert.Equal(
            """{"condition":"time","after":"22:00:00","before":"06:00:00"}""",
            Condition(rule, 0));
    }

    [Fact]
    public void Build_ServiceAction_WritesTheTargetAndTheData()
    {
        var rule = TimeRule("06:30");
        rule.Actions = [new RuleAction
        {
            Service = "climate.set_temperature",
            EntityId = "climate.bathroom",
            Data = ParseData("""{"temperature":22}""")
        }];

        Assert.Equal(
            """{"action":"climate.set_temperature","target":{"entity_id":"climate.bathroom"},"data":{"temperature":22}}""",
            Action(rule, 0));
    }

    [Fact]
    public void Build_NotifyAction_HasNoTarget()
    {
        var rule = TimeRule("06:30");
        rule.Actions = [new RuleAction { Service = "notify.mobile_app_phone", Data = ParseData("""{"message":"Shower ready"}""") }];

        Assert.Equal(
            """{"action":"notify.mobile_app_phone","data":{"message":"Shower ready"}}""",
            Action(rule, 0));
    }

    [Fact]
    public void Build_DryRun_TurnsEveryActionIntoALogbookLine_NamingTheDevice()
    {
        var rule = TimeRule("06:30");
        rule.Actions = [new RuleAction { Service = "switch.turn_on", EntityId = "switch.floor_heat" }];

        var config = AutomationBuilder.Build(Instruction(rule), dryRun: true);

        Assert.Equal(
            """{"action":"logbook.log","data":{"name":"Grubbling","message":"Dry run: would call switch.turn_on on switch.floor_heat","entity_id":"switch.floor_heat"}}""",
            config["actions"]![0]!.ToJsonString());
    }

    [Fact]
    public void Build_DryRun_LeavesOutTheDeviceForANotify()
    {
        var rule = TimeRule("06:30");
        rule.Actions = [new RuleAction { Service = "notify.mobile_app_phone" }];

        var config = AutomationBuilder.Build(Instruction(rule), dryRun: true);

        Assert.Equal(
            """{"action":"logbook.log","data":{"name":"Grubbling","message":"Dry run: would call notify.mobile_app_phone"}}""",
            config["actions"]![0]!.ToJsonString());
    }

    [Fact]
    public void Build_DryRun_KeepsTheTriggerAndTheConditions()
    {
        var rule = TimeRule("06:30", "mon");
        rule.Conditions = [new RuleCondition { Type = RuleTypes.State, EntityId = "switch.floor_heat", Is = "off" }];

        var real = AutomationBuilder.Build(Instruction(rule), dryRun: false);
        var dry = AutomationBuilder.Build(Instruction(rule), dryRun: true);

        Assert.Equal(real["triggers"]!.ToJsonString(), dry["triggers"]!.ToJsonString());
        Assert.Equal(real["conditions"]!.ToJsonString(), dry["conditions"]!.ToJsonString());
    }

    [Fact]
    public void IdFor_AndInstructionIdOf_RoundTrip()
    {
        var id = AutomationBuilder.IdFor(InstructionId);

        Assert.Equal("grubbling_abc12345", id);
        Assert.Equal(InstructionId, AutomationBuilder.InstructionIdOf(id));
    }

    [Theory]
    [InlineData("automation.kitchen_lights")]
    [InlineData("grubbling_")]
    [InlineData("")]
    [InlineData(null)]
    public void InstructionIdOf_IsNull_ForAnythingThatIsNotAGrubblingAutomation(string? automationId)
    {
        Assert.Null(AutomationBuilder.InstructionIdOf(automationId));
    }

    [Fact]
    public void WithoutManagedLine_RemovesOnlyTheGrubblingLine_AndKeepsTheUsersOwnText()
    {
        var description = "Managed by Grubbling. Change it in Grubbling, or edits here are flagged. Instruction abc12345.\nMy own note";

        Assert.Equal("My own note", AutomationBuilder.WithoutManagedLine(description));
    }

    [Fact]
    public void WithoutManagedLine_IsEmpty_WhenTheGrubblingLineIsAllThereIs()
    {
        var description = AutomationBuilder.Build(Instruction(TimeRule("06:30")), dryRun: false)["description"]!.GetValue<string>();

        Assert.Equal(string.Empty, AutomationBuilder.WithoutManagedLine(description));
    }

    static Instruction Instruction(Rule rule)
    {
        return new Instruction
        {
            Id = InstructionId,
            Text = "Floor heat on at 06:30",
            Summary = "Floor heat on at 06:30",
            Rule = rule
        };
    }

    static Rule TimeRule(string at, params string[] days)
    {
        return new Rule
        {
            Trigger = new RuleTrigger
            {
                Type = RuleTypes.Time,
                At = at,
                Days = days.Length == 0 ? null : days.ToList()
            },
            Actions = [new RuleAction { Service = "switch.turn_on", EntityId = "switch.floor_heat" }]
        };
    }

    static Rule StateRule(string entityId, string? to)
    {
        return new Rule
        {
            Trigger = new RuleTrigger { Type = RuleTypes.State, EntityId = entityId, To = to },
            Actions = [new RuleAction { Service = "switch.turn_on", EntityId = "switch.floor_heat" }]
        };
    }

    static JsonNode Trigger(Rule rule)
    {
        return AutomationBuilder.Build(Instruction(rule), dryRun: false)["triggers"]![0]!;
    }

    static string Condition(Rule rule, int index)
    {
        return AutomationBuilder.Build(Instruction(rule), dryRun: false)["conditions"]![index]!.ToJsonString();
    }

    static string Action(Rule rule, int index)
    {
        return AutomationBuilder.Build(Instruction(rule), dryRun: false)["actions"]![index]!.ToJsonString();
    }

    static Dictionary<string, JsonElement> ParseData(string json)
    {
        return JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json)!;
    }
}
