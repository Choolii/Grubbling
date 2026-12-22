using System.Text.Json;

namespace Grubbling.Agents;

// The JSON schemas of the tools' arguments. Each tool writes its schema as text and keeps the parsed copy.
public static class AgentSchema
{
    public static JsonElement Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}
