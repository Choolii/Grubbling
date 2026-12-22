using System.Text.Json;

namespace Grubbling.Agents;

// One thing an agent may do. It answers with text, usually compact JSON. Bad arguments and an entity outside the scope
// are answered with an error text, never thrown, so the AI can correct itself.
public interface IAgentTool
{
    string Name { get; }

    // One line, shown on the agents page.
    string Description { get; }

    // "read" or "note" (see AgentToolLevels).
    string Level { get; }

    // The JSON schema of the arguments the model fills in.
    JsonElement Parameters { get; }

    Task<string> RunAsync(JsonElement arguments, AgentToolContext context, CancellationToken ct);
}

// How far a tool reaches. Read tools only look. A note tool writes a line on the timeline, and nothing else. A say tool sends
// a notification. A suggest tool proposes something, which the user approves with one click, so nothing in the home changes.
public static class AgentToolLevels
{
    public const string Read = "read";

    public const string Note = "note";

    public const string Say = "say";

    public const string Suggest = "suggest";

    // A tool that acts on a device or an instruction. Each call is checked in code, and most ask the user first (see AgentActionAsker).
    public const string Act = "act";
}
