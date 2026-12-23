using System.Text.Json;

namespace Grubbling.Agents;

// The changes Grubbling may ask for in the chat. Each is an MCP tool of the same name, and runs only when the user has
// approved it. Deleting, clearing history and settings are not here: the user does those on their own pages.
public static class ChatChanges
{
    // The names of the changes, each with the arguments it takes. Any other argument the model writes is dropped, so the
    // card never leaves out something that would be sent.
    static readonly Dictionary<string, string[]> Arguments = new(StringComparer.Ordinal)
    {
        ["create_instruction"] = ["text"],
        ["redraft_instruction"] = ["id", "text"],
        ["answer_instruction"] = ["id", "answer"],
        ["activate_instruction"] = ["id"],
        ["pause_instruction"] = ["id"],
        ["clear_override"] = ["entityId"],
        ["remake_day_plan"] = [],
        ["run_agent"] = ["id"],
        ["add_home_note"] = ["text", "entity_id"]
    };

    public static IReadOnlyCollection<string> Names => Arguments.Keys;

    public static bool Has(string name)
    {
        return Arguments.ContainsKey(name);
    }

    // The arguments the change takes, with the empty ones left out. All of them are text.
    public static Dictionary<string, JsonElement> Keep(string name, JsonElement arguments)
    {
        var kept = new Dictionary<string, JsonElement>();
        foreach (var argument in Arguments[name])
        {
            var text = AgentArguments.Text(arguments, argument)?.Trim();
            if (!string.IsNullOrEmpty(text))
            {
                kept[argument] = JsonSerializer.SerializeToElement(text);
            }
        }

        return kept;
    }
}

// A change in words, as the card shows it, or the problem with it. The code writes these words and not the model, so the
// user approves what will really happen. The fingerprint tells whether what the change is about is still the same.
public sealed record ChatChange(string Title, string Details, string Fingerprint, string? Problem)
{
    public static ChatChange Refused(string problem)
    {
        return new ChatChange(string.Empty, string.Empty, string.Empty, problem);
    }
}
