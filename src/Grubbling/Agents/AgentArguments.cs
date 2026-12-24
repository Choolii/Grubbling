using System.Text.Json;

namespace Grubbling.Agents;

// Reads the arguments a tool was given. A missing or wrong value gives null, and the tool answers with an error text.
public static class AgentArguments
{
    public static string? Text(JsonElement arguments, string name)
    {
        if (!TryProperty(arguments, name, out var value) || value.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        return value.GetString();
    }

    public static int? Int(JsonElement arguments, string name)
    {
        if (!TryProperty(arguments, name, out var value) || value.ValueKind != JsonValueKind.Number)
        {
            return null;
        }

        return value.TryGetInt32(out var number) ? number : null;
    }

    // False when the value is missing or is not true.
    public static bool IsTrue(JsonElement arguments, string name)
    {
        return TryProperty(arguments, name, out var value) && value.ValueKind == JsonValueKind.True;
    }

    // False when the value is missing or null.
    public static bool Has(JsonElement arguments, string name)
    {
        return TryProperty(arguments, name, out var value) && value.ValueKind != JsonValueKind.Null;
    }

    // The list of texts. Null when the value is not a list, or when one of its items is not text.
    public static List<string>? Strings(JsonElement arguments, string name)
    {
        if (!TryProperty(arguments, name, out var value) || value.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var items = new List<string>();
        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            items.Add(item.GetString() ?? string.Empty);
        }

        return items;
    }

    // Only an object has properties. Anything else, such as an empty answer from a model, has none.
    static bool TryProperty(JsonElement arguments, string name, out JsonElement value)
    {
        if (arguments.ValueKind != JsonValueKind.Object)
        {
            value = default;
            return false;
        }

        return arguments.TryGetProperty(name, out value);
    }
}
