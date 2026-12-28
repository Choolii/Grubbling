using System.Text.Json;
using Grubbling.Executor;

namespace Grubbling.Agents;

// Writes one line on the timeline under the agent's name. This is the only write an agent can make. A test run writes
// nothing, and the run log keeps the note as the step's arguments.
public sealed class WriteNoteTool(ActionLog log, TimeProvider timeProvider) : IAgentTool
{
    public const int MaxLength = 300;

    public string Name => "write_note";

    public string Description => "Write one line on the timeline under the agent's name.";

    public string Level => AgentToolLevels.Note;

    public JsonElement Parameters { get; } = AgentSchema.Parse("""
        {
          "type": "object",
          "properties": {
            "text": { "type": "string", "description": "In English, at most 300 characters" }
          },
          "required": ["text"]
        }
        """);

    public async Task<string> RunAsync(JsonElement arguments, AgentToolContext context, CancellationToken ct)
    {
        var text = AgentArguments.Text(arguments, "text")?.Trim();
        if (string.IsNullOrWhiteSpace(text))
        {
            return AgentAnswer.Error("text is needed: the line to write.");
        }

        if (text.Length > MaxLength)
        {
            return AgentAnswer.Error($"text is at most {MaxLength} characters.");
        }

        if (context.TestRun)
        {
            return AgentAnswer.Json(new { ok = true, testRun = true });
        }

        await log.AddAsync(new LogEntry
        {
            TimeUtc = timeProvider.GetUtcNow(),
            Kind = LogKinds.AgentNote,
            AgentName = context.Agent.Name,
            Message = text
        }, ct);

        return AgentAnswer.Json(new { ok = true });
    }
}
