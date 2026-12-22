using System.Text.Json;
using Grubbling.Rules;
using Xunit;

namespace Grubbling.Tests.Rules;

// The examples below are copied from the drafting prompt. If these fail, the models no longer match the prompt.
public sealed class DraftJsonShapeTests
{
    static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    [Fact]
    public void QuestionsExample_ParsesQuestions()
    {
        const string json = """
            {
              "kind": "questions",
              "questions": ["Which heater do you mean: the bathroom floor or the hallway radiator?"]
            }
            """;

        var draft = Parse(json);

        Assert.Equal(RuleTypes.QuestionsKind, draft.Kind);
        Assert.Single(draft.Questions!);
        Assert.Null(draft.Rule);
        Assert.Null(draft.Goal);
    }

    [Fact]
    public void OnWhenExpensiveExample_ParsesASwitchWithNoSetting()
    {
        const string json = """
            {
              "kind": "adjustment",
              "summary": "Turn on high price mode when electricity costs over 6 kr/kWh, and during short price peaks.",
              "adjustment": {
                "entityId": "input_boolean.high_price_mode",
                "onWhenExpensive": true,
                "minValue": 0,
                "maxValue": 0,
                "normalValue": null,
                "guardSensorIds": [],
                "guardBelow": null,
                "intent": "Always over 6 kr/kWh, and during short, sharp price peaks."
              }
            }
            """;

        var adjustment = Parse(json).Adjustment!;

        Assert.True(adjustment.OnWhenExpensive);
        Assert.Equal("input_boolean.high_price_mode", adjustment.EntityId);
        Assert.Null(adjustment.Runs);
    }

    [Fact]
    public void QuotaExample_ParsesASwitchWithAnAmountPerPeriod()
    {
        const string json = """
            {
              "kind": "adjustment",
              "summary": "Charge the car about 40 kWh a week, in the cheapest hours.",
              "adjustment": {
                "entityId": "switch.car_charger_enable",
                "minValue": 0,
                "maxValue": 0,
                "normalValue": null,
                "guardSensorIds": [],
                "guardBelow": null,
                "quota": { "amount": 40, "unit": "kWh", "everyDays": 7, "meterSensorId": "sensor.car_charger_energy", "perHour": 7 },
                "intent": "About 40 kWh a week, preferably when electricity is cheap."
              }
            }
            """;

        var adjustment = Parse(json).Adjustment!;

        Assert.NotNull(adjustment.Quota);
        Assert.Equal(40m, adjustment.Quota.Amount);
        Assert.Equal("kWh", adjustment.Quota.Unit);
        Assert.Equal(7, adjustment.Quota.EveryDays);
        Assert.Equal("sensor.car_charger_energy", adjustment.Quota.MeterSensorId);
        Assert.Equal(7m, adjustment.Quota.PerHour);
    }

    [Fact]
    public void NumberRaiseExample_ParsesNumberLimitsAndRaise()
    {
        const string json = """
            {
              "kind": "adjustment",
              "summary": "Raise the heat pump's offset to at most +10 at night before expensive days, one degree every 20 minutes.",
              "adjustment": {
                "entityId": "number.space_heating_temperature_control",
                "minValue": 0,
                "maxValue": 10,
                "normalValue": null,
                "guardSensorIds": ["sensor.space_heating_indoor_temperature"],
                "guardBelow": null,
                "raise": { "step": 1, "everyMinutes": 20 },
                "intent": "Store heat at night when the next day is expensive for long stretches, without starting the immersion heater."
              },
              "assumptions": [
                "Back to the setting it has when a raise starts (0 now).",
                "The house's warmth is read from Indoor Temperature."
              ]
            }
            """;

        var adjustment = Parse(json).Adjustment!;

        Assert.Equal("number.space_heating_temperature_control", adjustment.EntityId);
        Assert.Equal(0m, adjustment.MinValue);
        Assert.Equal(10m, adjustment.MaxValue);
        Assert.Null(adjustment.NormalValue);
        Assert.Single(adjustment.GuardSensorIds);
        Assert.Null(adjustment.GuardBelow);
        Assert.Equal(1m, adjustment.Raise!.Step);
        Assert.Equal(20, adjustment.Raise.EveryMinutes);
    }

    [Fact]
    public void RuleExample_ParsesTriggerConditionAndAction()
    {
        const string json = """
            {
              "kind": "rule",
              "summary": "When the balcony door opens while the heat pump is on, send a notification.",
              "rule": {
                "trigger": { "type": "state", "entityId": "binary_sensor.balcony_door", "to": "on" },
                "conditions": [
                  { "type": "state", "entityId": "climate.heat_pump", "is": "heat" }
                ],
                "actions": [
                  { "service": "notify.notify", "entityId": null, "data": { "message": "The balcony door is open while heating." } }
                ]
              }
            }
            """;

        var draft = Parse(json);

        var rule = draft.Rule!;
        Assert.Equal(RuleTypes.State, rule.Trigger!.Type);
        Assert.Equal("binary_sensor.balcony_door", rule.Trigger.EntityId);
        Assert.Equal("on", rule.Trigger.To);
        var condition = Assert.Single(rule.Conditions!);
        Assert.Equal("heat", condition.Is);
        var action = Assert.Single(rule.Actions!);
        Assert.Equal("notify.notify", action.Service);
        Assert.Null(action.EntityId);
        Assert.Equal("The balcony door is open while heating.", action.Data!["message"].GetString());
    }

    [Fact]
    public void GoalExample_ParsesRunHoursAndReadyBy()
    {
        const string json = """
            {
              "kind": "goal",
              "summary": "Heat the water for at least 2 hours before 06:30 and before 18:00, in the cheapest hours.",
              "goal": {
                "entityId": "switch.water_heater",
                "runHours": 2.0,
                "readyBy": ["06:30", "18:00"],
                "days": ["mon","tue","wed","thu","fri","sat","sun"],
                "oneRun": false
              }
            }
            """;

        var draft = Parse(json);

        var goal = draft.Goal!;
        Assert.Equal("switch.water_heater", goal.EntityId);
        Assert.Equal(2.0m, goal.RunHours);
        Assert.Equal(["06:30", "18:00"], goal.ReadyBy);
        Assert.Equal(7, goal.Days!.Count);
        Assert.False(goal.OneRun);
    }

    [Fact]
    public void OneRunGoal_ParsesOneRun()
    {
        const string json = """
            {
              "kind": "goal",
              "summary": "Run the dishwasher in one go before 07:00.",
              "goal": { "entityId": "switch.dishwasher", "runHours": 2.0, "readyBy": ["07:00"], "oneRun": true }
            }
            """;

        Assert.True(Parse(json).Goal!.OneRun);
    }

    [Fact]
    public void TimeTriggerExample_ParsesAtAndDays()
    {
        const string json = """
            {
              "kind": "rule",
              "summary": "Turn the lamp off at 23:00 on weekdays.",
              "rule": {
                "trigger": { "type": "time", "at": "23:00", "days": ["mon","tue","wed","thu","fri"] },
                "conditions": [],
                "actions": [ { "service": "light.turn_off", "entityId": "light.kitchen" } ]
              }
            }
            """;

        var trigger = Parse(json).Rule!.Trigger!;

        Assert.Equal(RuleTypes.Time, trigger.Type);
        Assert.Equal("23:00", trigger.At);
        Assert.Equal(5, trigger.Days!.Count);
    }

    [Fact]
    public void NumericAndTimeBetweenExamples_ParseLimitsAndTimes()
    {
        const string json = """
            {
              "kind": "rule",
              "summary": "Close the cover when it is hot in the afternoon.",
              "rule": {
                "trigger": { "type": "numeric", "entityId": "sensor.living_room_temperature", "above": 25.0 },
                "conditions": [
                  { "type": "numeric", "entityId": "sensor.living_room_temperature", "below": 30.5 },
                  { "type": "time_between", "after": "12:00", "before": "18:00" }
                ],
                "actions": [ { "service": "cover.close_cover", "entityId": "cover.garage_door" } ]
              }
            }
            """;

        var rule = Parse(json).Rule!;
        var conditions = rule.Conditions!;

        Assert.Equal(25.0m, rule.Trigger!.Above);
        Assert.Equal(30.5m, conditions[0].Below);
        Assert.Equal("12:00", conditions[1].After);
        Assert.Equal("18:00", conditions[1].Before);
    }

    [Fact]
    public void AdjustmentExample_ParsesLimitsGuardAndAssumptions()
    {
        const string json = """
            {
              "kind": "adjustment",
              "summary": "Lower the heat pump when electricity is most expensive, never below 17 °C, and not while the indoor temperature is under 20 °C.",
              "adjustment": {
                "entityId": "climate.luftvarmepump",
                "minValue": 17,
                "maxValue": 21,
                "normalValue": null,
                "guardSensorIds": ["sensor.vardagsrum_temperatur", "sensor.sovrum_temperatur"],
                "guardBelow": 20,
                "intent": "Save money when electricity is most expensive during the day."
              },
              "assumptions": [
                "Back to the setting the heat pump has when a change starts (21 °C now).",
                "Lowest 17 °C, 4 degrees under the current setting.",
                "Guarded by the two indoor thermometers."
              ]
            }
            """;

        var draft = Parse(json);

        var adjustment = draft.Adjustment!;
        Assert.Equal(RuleTypes.AdjustmentKind, draft.Kind);
        Assert.Equal("climate.luftvarmepump", adjustment.EntityId);
        Assert.Equal(17m, adjustment.MinValue);
        Assert.Equal(21m, adjustment.MaxValue);
        Assert.Null(adjustment.NormalValue);
        Assert.Equal(2, adjustment.GuardSensorIds.Count);
        Assert.Equal(20m, adjustment.GuardBelow);
        Assert.Equal(3, draft.Assumptions!.Count);
    }

    static DraftResult Parse(string json)
    {
        return JsonSerializer.Deserialize<DraftResult>(json, Options)!;
    }
}
