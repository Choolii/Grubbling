namespace Grubbling.Llm;

// One call the model asked for. The id is what the answer must name, and the arguments are the JSON text the model wrote.
public sealed record ToolCall(string Id, string Name, string ArgumentsJson);
