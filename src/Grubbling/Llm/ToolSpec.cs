using System.Text.Json;

namespace Grubbling.Llm;

// One tool the model may call. Parameters is the JSON schema of its arguments. It is sent as a "function" in the tools list.
public sealed record ToolSpec(string Name, string Description, JsonElement Parameters);
