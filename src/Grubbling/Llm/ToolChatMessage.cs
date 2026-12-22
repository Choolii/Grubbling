using System.Text.Json.Serialization;

namespace Grubbling.Llm;

// One message in a conversation that may use tools. Role is system, user, assistant or tool.
// An assistant message that asked for tools carries ToolCalls. A tool message names the call it answers in ToolCallId.
// Nulls are left out of the request, so the server sees only what each message has.
public sealed record ToolChatMessage(
    [property: JsonPropertyName("role")] string Role,
    [property: JsonPropertyName("content"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Content,
    [property: JsonIgnore] List<ToolCall>? ToolCalls = null,
    [property: JsonPropertyName("tool_call_id"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ToolCallId = null)
{
    // The calls in the shape the API expects. The record keeps the plain calls, and only the request uses this shape.
    [JsonPropertyName("tool_calls")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<object>? SentToolCalls => ToolCalls?
        .Select(call => (object)new
        {
            id = call.Id,
            type = "function",
            function = new { name = call.Name, arguments = call.ArgumentsJson }
        })
        .ToList();

    public static ToolChatMessage User(string content)
    {
        return new ToolChatMessage("user", content);
    }

    public static ToolChatMessage Assistant(string? content, List<ToolCall>? toolCalls = null)
    {
        return new ToolChatMessage("assistant", content, toolCalls);
    }

    // The answer to one call. The id must be the one the model gave in its call.
    public static ToolChatMessage ToolResult(string toolCallId, string content)
    {
        return new ToolChatMessage("tool", content, null, toolCallId);
    }
}
