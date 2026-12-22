using System.Text.Json;
using System.Text.Json.Nodes;
using Grubbling.Rules;

namespace Grubbling.Automations;

// Turns a rule into a Home Assistant automation, in the syntax of Home Assistant 2024.10 and later ("triggers",
// "conditions", "actions", and "trigger", "condition", "action" inside them). Pure: the caller sends the result.
public static class AutomationBuilder
{
    // The automation id is this prefix and the instruction id. The prefix is how Grubbling's automations are told apart.
    public const string IdPrefix = "grubbling_";
    public const string PreviewAliasPrefix = "Grubbling preview: ";

    // The line that marks an automation as Grubbling's. Removing it hands the automation to the user (see WithoutManagedLine).
    public const string ManagedLine = "Managed by Grubbling.";

    public static string IdFor(string instructionId)
    {
        return IdPrefix + instructionId;
    }

    // The instruction id of a Grubbling automation, or null for any other automation.
    public static string? InstructionIdOf(string? automationId)
    {
        if (automationId is null || !automationId.StartsWith(IdPrefix, StringComparison.Ordinal))
        {
            return null;
        }

        var instructionId = automationId[IdPrefix.Length..];
        return instructionId.Length == 0 ? null : instructionId;
    }

    // The description without the Grubbling line. Any other text the user added is kept.
    public static string WithoutManagedLine(string? description)
    {
        var lines = (description ?? string.Empty)
            .Split('\n')
            .Where(line => !line.Trim().StartsWith(ManagedLine, StringComparison.Ordinal));

        return string.Join("\n", lines).Trim();
    }

    public static JsonObject Build(Instruction instruction, bool dryRun)
    {
        var rule = instruction.Rule ?? throw new InvalidOperationException("Only a rule becomes an automation.");
        var conditions = Conditions(rule);

        return new JsonObject
        {
            ["id"] = IdFor(instruction.Id),
            ["alias"] = (instruction.PreviewOnly ? PreviewAliasPrefix : "Grubbling: ") + (instruction.Summary ?? instruction.Text),
            ["description"] = Description(instruction.Id),
            ["mode"] = "single",
            ["triggers"] = Triggers(rule),
            ["conditions"] = instruction.PreviewOnly ? new JsonArray() : conditions,
            ["actions"] = instruction.PreviewOnly
                ? AutomationPreview.Actions(instruction.AutomationId, conditions)
                : Actions(rule, dryRun)
        };
    }

    // Any of the triggers starts the automation, so each one is written as its own trigger.
    static JsonArray Triggers(Rule rule)
    {
        if (rule.AllTriggers.Count == 0)
        {
            throw new InvalidOperationException("The rule has no trigger.");
        }

        var triggers = new JsonArray();
        foreach (var trigger in rule.AllTriggers)
        {
            if (trigger is null)
            {
                throw new InvalidOperationException("The rule has an empty trigger.");
            }

            triggers.Add(Trigger(trigger));
        }

        return triggers;
    }

    static string Description(string instructionId)
    {
        return $"{ManagedLine} Change it in Grubbling, or edits here are flagged. Instruction {instructionId}.";
    }

    static JsonObject Trigger(RuleTrigger trigger)
    {
        return trigger.Type switch
        {
            RuleTypes.Time => TimeTrigger(trigger),
            RuleTypes.Sunrise or RuleTypes.Sunset => SunTrigger(trigger),
            RuleTypes.State => StateTrigger(trigger),
            RuleTypes.Numeric => NumericTrigger(trigger),
            _ => throw new InvalidOperationException($"'{trigger.Type}' is not a trigger type.")
        };
    }

    // The trigger time is written with seconds, as Home Assistant shows it. The days are a condition, not part of the trigger.
    static JsonObject TimeTrigger(RuleTrigger trigger)
    {
        return new JsonObject
        {
            ["trigger"] = "time",
            ["at"] = $"{trigger.At}:00"
        };
    }

    // Home Assistant works out the time from the home's location, so the rule follows the season by itself.
    static JsonObject SunTrigger(RuleTrigger trigger)
    {
        var node = new JsonObject
        {
            ["trigger"] = "sun",
            ["event"] = trigger.Type
        };

        if (trigger.OffsetMinutes is { } offset && offset != 0)
        {
            var sign = offset < 0 ? "-" : string.Empty;
            var minutes = Math.Abs(offset);
            node["offset"] = $"{sign}{minutes / 60:00}:{minutes % 60:00}:00";
        }

        return node;
    }

    // Placeholders are left out on both sides. Home Assistant reports a restart as a change from unknown to a value,
    // and a device coming back online as a change from unavailable. Neither is something the person did, so neither fires.
    // The from or to filter also stops Home Assistant from firing on attribute-only changes, which the rule never used.
    static JsonObject StateTrigger(RuleTrigger trigger)
    {
        var node = new JsonObject
        {
            ["trigger"] = "state",
            ["entity_id"] = trigger.EntityId,
            ["not_from"] = PlaceholderStates()
        };

        // "to" and "not_to" cannot be set together, so a rule without "to" leaves placeholders out with "not_to" instead.
        if (string.IsNullOrWhiteSpace(trigger.To))
        {
            node["not_to"] = PlaceholderStates();
        }
        else
        {
            node["to"] = trigger.To;
        }

        AddFor(node, trigger.ForMinutes);
        return node;
    }

    // Home Assistant's numeric_state trigger fires when the value crosses a limit, not on every update past it.
    static JsonObject NumericTrigger(RuleTrigger trigger)
    {
        var node = new JsonObject
        {
            ["trigger"] = "numeric_state",
            ["entity_id"] = trigger.EntityId
        };

        AddLimits(node, trigger.Above, trigger.Below);
        AddFor(node, trigger.ForMinutes);
        return node;
    }

    // Home Assistant 2024.10 and later writes the wait as hours, minutes and seconds. The state must hold that long first.
    static void AddFor(JsonObject node, int? minutes)
    {
        if (minutes is not { } total)
        {
            return;
        }

        node["for"] = new JsonObject
        {
            ["hours"] = total / 60,
            ["minutes"] = total % 60,
            ["seconds"] = 0
        };
    }

    static JsonArray Conditions(Rule rule)
    {
        var conditions = new JsonArray();

        // Days go first. Home Assistant reads the weekday when the trigger fires, which is the day the rule means.
        // The validator only lets days through for a single daily trigger, so that is the only trigger they can belong to.
        if (rule.AllTriggers is [{ Days: { } days } only] && RuleTypes.IsDaily(only.Type))
        {
            conditions.Add(new JsonObject
            {
                ["condition"] = "time",
                ["weekday"] = DaysOf(days)
            });
        }

        foreach (var condition in rule.Conditions ?? [])
        {
            conditions.Add(Condition(condition));
        }

        return conditions;
    }

    static JsonObject Condition(RuleCondition condition)
    {
        return condition.Type switch
        {
            RuleTypes.State => StateCondition(condition),
            RuleTypes.Numeric => NumericCondition(condition),
            RuleTypes.TimeBetween => TimeBetweenCondition(condition),
            RuleTypes.Any => AnyCondition(condition),
            _ => throw new InvalidOperationException($"'{condition.Type}' is not a condition type.")
        };
    }

    static JsonObject AnyCondition(RuleCondition condition)
    {
        var alternatives = new JsonArray();
        foreach (var alternative in condition.AnyOf ?? [])
        {
            alternatives.Add(Condition(alternative));
        }

        return new JsonObject
        {
            ["condition"] = "or",
            ["conditions"] = alternatives
        };
    }

    static JsonObject StateCondition(RuleCondition condition)
    {
        return new JsonObject
        {
            ["condition"] = "state",
            ["entity_id"] = condition.EntityId,
            ["state"] = condition.Is
        };
    }

    static JsonObject NumericCondition(RuleCondition condition)
    {
        var node = new JsonObject
        {
            ["condition"] = "numeric_state",
            ["entity_id"] = condition.EntityId
        };

        AddLimits(node, condition.Above, condition.Below);
        return node;
    }

    // Home Assistant's time condition holds from "after" up to "before". When "after" is later than "before", such as
    // 22:00 to 06:00, it holds from "after" until midnight and from midnight until "before", so it crosses midnight.
    // Equal times are different: Home Assistant then holds all day, so the validator refuses them.
    static JsonObject TimeBetweenCondition(RuleCondition condition)
    {
        return new JsonObject
        {
            ["condition"] = "time",
            ["after"] = $"{condition.After}:00",
            ["before"] = $"{condition.Before}:00"
        };
    }

    // One action per service call, in the order the rule has them. Dry run keeps the same steps, but each one writes a
    // logbook line instead of calling the device.
    static JsonArray Actions(Rule rule, bool dryRun)
    {
        var actions = new JsonArray();
        foreach (var action in rule.Actions ?? [])
        {
            actions.Add(dryRun ? DryRunAction(action) : ServiceAction(action));
        }

        return actions;
    }

    static JsonObject ServiceAction(RuleAction action)
    {
        var node = new JsonObject
        {
            ["action"] = action.Service
        };

        if (HasEntity(action))
        {
            node["target"] = new JsonObject
            {
                ["entity_id"] = action.EntityId
            };
        }

        if (action.Data is { Count: > 0 })
        {
            node["data"] = DataOf(action.Data);
        }

        return node;
    }

    // The logbook shows the line in Home Assistant, so a dry run is visible without touching the device.
    static JsonObject DryRunAction(RuleAction action)
    {
        var call = HasEntity(action) ? $"{action.Service} on {action.EntityId}" : action.Service;
        var data = new JsonObject
        {
            ["name"] = "Grubbling",
            ["message"] = $"Dry run: would call {call}"
        };

        if (HasEntity(action))
        {
            data["entity_id"] = action.EntityId;
        }

        return new JsonObject
        {
            ["action"] = "logbook.log",
            ["data"] = data
        };
    }

    static JsonObject DataOf(Dictionary<string, JsonElement> data)
    {
        var node = new JsonObject();
        foreach (var pair in data)
        {
            node[pair.Key] = JsonSerializer.SerializeToNode(pair.Value);
        }

        return node;
    }

    static void AddLimits(JsonObject node, decimal? above, decimal? below)
    {
        if (above is { } aboveLimit)
        {
            node["above"] = aboveLimit;
        }

        if (below is { } belowLimit)
        {
            node["below"] = belowLimit;
        }
    }

    static JsonArray DaysOf(List<string> days)
    {
        var array = new JsonArray();
        foreach (var day in days)
        {
            array.Add(day);
        }

        return array;
    }

    static JsonArray PlaceholderStates()
    {
        return new JsonArray("unavailable", "unknown");
    }

    static bool HasEntity(RuleAction action)
    {
        return !string.IsNullOrWhiteSpace(action.EntityId);
    }
}
