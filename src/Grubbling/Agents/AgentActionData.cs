using System.Text.Json;

namespace Grubbling.Agents;

// The data an agent may send with a service. Only the keys here are allowed, for the domain they belong to, and each key has
// its range or its words. Anything else is refused, so the AI cannot send a target such as entity_id through the data.
public static class AgentActionData
{
    static readonly string[] HvacModes = ["off", "heat", "cool", "auto", "heat_cool", "dry", "fan_only"];

    static readonly Dictionary<string, Dictionary<string, DataRule>> KeysByDomain = new()
    {
        ["light"] = new() { ["brightness_pct"] = DataRule.Between(1, 100) },
        ["climate"] = new()
        {
            ["temperature"] = DataRule.Between(5, 30),
            ["hvac_mode"] = DataRule.OneOf(HvacModes)
        },
        ["water_heater"] = new() { ["temperature"] = DataRule.Between(30, 75) }
    };

    // Null when the data fits. Otherwise the first problem, as a plain sentence the AI reads. No data at all is fine.
    public static string? FindProblem(string domain, JsonElement? data)
    {
        if (data is null)
        {
            return null;
        }

        if (data.Value.ValueKind != JsonValueKind.Object)
        {
            return "data must be an object, such as {\"temperature\": 21}.";
        }

        var keys = KeysByDomain.GetValueOrDefault(domain) ?? [];
        foreach (var property in data.Value.EnumerateObject())
        {
            if (!keys.TryGetValue(property.Name, out var rule))
            {
                return $"'{property.Name}' is not allowed for {domain}.";
            }

            var problem = rule.FindProblem(property.Name, property.Value);
            if (problem is not null)
            {
                return problem;
            }
        }

        return null;
    }
}

// One data key. A number is checked against its range, and a word against its list. Only one of the two is set.
public sealed class DataRule
{
    double min;

    double max;

    string[] words = [];

    bool isNumber;

    public static DataRule Between(double min, double max)
    {
        return new DataRule { min = min, max = max, isNumber = true };
    }

    public static DataRule OneOf(string[] words)
    {
        return new DataRule { words = words };
    }

    public string? FindProblem(string key, JsonElement value)
    {
        return isNumber ? NumberProblem(key, value) : WordProblem(key, value);
    }

    string? NumberProblem(string key, JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Number && value.GetDouble() >= min && value.GetDouble() <= max)
        {
            return null;
        }

        return $"{key} must be a number from {min} to {max}.";
    }

    string? WordProblem(string key, JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.String && words.Contains(value.GetString()))
        {
            return null;
        }

        return $"{key} must be one of: {string.Join(", ", words)}.";
    }
}
