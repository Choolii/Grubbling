using System.Text.Json;
using System.Text.Json.Serialization;

namespace Grubbling.Llm;

// One piece of a streamed reply. Every other field is ignored. Error is set when the server fails in the middle.
public sealed record StreamPiece(
    List<StreamedChoice>? Choices,
    [property: JsonPropertyName("usage")] ReplyUsage? Usage,
    JsonElement? Error);

public sealed record StreamedChoice(
    StreamedDelta? Delta,
    [property: JsonPropertyName("finish_reason")] string? FinishReason);

public sealed record StreamedDelta(
    string? Content,
    [property: JsonPropertyName("tool_calls")] List<StreamedCallPiece>? ToolCalls);

public sealed record StreamedCallPiece(int? Index, string? Id, ToolReplyFunction? Function);
