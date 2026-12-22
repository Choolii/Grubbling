using System.Text.Json.Serialization;

namespace Grubbling.Llm;

// The part of an OpenAI-style chat reply that Grubbling reads. Every other field is ignored.
public sealed record CompletionReply(
    List<CompletionChoice>? Choices,
    [property: JsonPropertyName("usage")] ReplyUsage? Usage = null);

public sealed record CompletionChoice(ChatMessage? Message);
