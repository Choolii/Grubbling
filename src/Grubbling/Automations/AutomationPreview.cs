using System.Text.Json.Nodes;
using Grubbling.HomeAssistant;

namespace Grubbling.Automations;

// Each condition still runs in Home Assistant and in the original order. Putting it in an if step lets Home Assistant
// report the first condition that blocked the actions.
static class AutomationPreview
{
    public static JsonArray Actions(string automationId, JsonArray conditions)
    {
        JsonArray actions = [Report(automationId, null)];
        foreach (var condition in conditions.OfType<JsonObject>().Reverse())
        {
            actions =
            [
                new JsonObject
                {
                    ["if"] = new JsonArray(condition.DeepClone()),
                    ["then"] = actions,
                    ["else"] = new JsonArray(Report(automationId, Describe(condition)))
                }
            ];
        }

        return actions;
    }

    static JsonObject Report(string automationId, string? blockedBy)
    {
        return new JsonObject
        {
            ["event"] = AutomationFired.PreviewEvent,
            ["event_data"] = new JsonObject
            {
                ["item_id"] = automationId,
                ["blocked_by"] = blockedBy ?? string.Empty
            }
        };
    }

    static string Describe(JsonObject condition)
    {
        var entity = condition["entity_id"]?.GetValue<string>();
        return condition["condition"]?.GetValue<string>() switch
        {
            "state" => $"{entity} must be {condition["state"]}",
            "numeric_state" => NumericDescription(condition, entity),
            "time" when condition["weekday"] is JsonArray days => $"Scheduled days are {string.Join(", ", days)}",
            "time" => $"Time must be between {condition["after"]} and {condition["before"]}",
            "or" when condition["conditions"] is JsonArray alternatives =>
                $"One of these must hold: {string.Join("; ", alternatives.OfType<JsonObject>().Select(Describe))}",
            _ => "A rule condition was not met"
        };
    }

    static string NumericDescription(JsonObject condition, string? entity)
    {
        var limits = new List<string>();
        if (condition["above"] is { } above)
        {
            limits.Add($"above {above}");
        }
        if (condition["below"] is { } below)
        {
            limits.Add($"below {below}");
        }

        return $"{entity} must be {string.Join(" and ", limits)}";
    }
}
