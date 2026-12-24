using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Grubbling.Agents;

// The answers the tools give. Compact JSON, or an error text. One place, so every tool answers the same way.
public static class AgentAnswer
{
    // Nulls are left out, so the AI reads only what there is. Quotes and apostrophes are written as they are, not as
    // escapes, because the AI reads this text and the run log shows it. The text is never put in a web page.
    static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static string Json(object value)
    {
        return JsonSerializer.Serialize(value, Options);
    }

    public static string Error(string message)
    {
        return Json(new { error = message });
    }

    // True for an answer that says the call did not work: an error from here, or one from an MCP tool (see McpApi).
    public static bool IsError(string answer)
    {
        return answer.StartsWith("{\"error\":", StringComparison.Ordinal) || answer.StartsWith("{\"mcpError\":", StringComparison.Ordinal);
    }

    public static string OutOfScope(string entityId)
    {
        return Error($"{entityId} is not in this agent's scope");
    }
}
