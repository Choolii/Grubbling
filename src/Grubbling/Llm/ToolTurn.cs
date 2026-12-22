namespace Grubbling.Llm;

// What one call with tools gave back. Content is the text the model wrote, if any. Calls are the tools it asked for, in order.
// Usage is null when the provider did not report it.
public sealed record ToolTurn(string? Content, List<ToolCall> Calls, TokenUsage? Usage);
