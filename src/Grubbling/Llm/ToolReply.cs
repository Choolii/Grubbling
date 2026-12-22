using System.Text.Json.Serialization;

namespace Grubbling.Llm;

// The part of a chat reply that tool calls need. Every other field is ignored. The JSON names are set here, because the
// reply uses snake_case for the tool fields and the usage.
public sealed record ToolReply(
    List<ToolReplyChoice>? Choices,
    [property: JsonPropertyName("usage")] ReplyUsage? Usage);

public sealed record ToolReplyChoice(ToolReplyMessage? Message);

public sealed record ToolReplyMessage(
    string? Content,
    [property: JsonPropertyName("tool_calls")] List<ToolReplyCall>? ToolCalls);

public sealed record ToolReplyCall(string? Id, ToolReplyFunction? Function);

public sealed record ToolReplyFunction(string? Name, string? Arguments);

public sealed record ReplyUsage(
    [property: JsonPropertyName("prompt_tokens")] int? PromptTokens,
    [property: JsonPropertyName("completion_tokens")] int? CompletionTokens);
