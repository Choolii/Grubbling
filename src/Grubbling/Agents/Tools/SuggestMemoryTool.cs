using System.Text.Json;

namespace Grubbling.Agents;

// Proposes a note for the home's memory, such as "the bathroom floor takes 2 hours to warm up". The user saves it with one
// click on the Home page. Nothing is saved here.
public sealed class SuggestMemoryTool(AgentSuggestionStore suggestions, TimeProvider timeProvider) : IAgentTool
{
    public const string ToolName = "suggest_memory";

    public const int MaxTextLength = 300;

    public string Name => ToolName;

    public string Description => "Suggest a note for the home's memory, which the user saves with one click.";

    public string Level => AgentToolLevels.Suggest;

    public JsonElement Parameters { get; } = AgentSchema.Parse("""
        {
          "type": "object",
          "properties": {
            "text": { "type": "string", "description": "The note, at most 300 characters" },
            "entityId": { "type": "string", "description": "The device the note is about. Leave it out for a note about the home." },
            "reason": { "type": "string", "description": "Why, in one sentence, at most 200 characters" }
          },
          "required": ["text", "reason"]
        }
        """);

    public async Task<string> RunAsync(JsonElement arguments, AgentToolContext context, CancellationToken ct)
    {
        var text = AgentArguments.Text(arguments, "text")?.Trim();
        var reason = AgentArguments.Text(arguments, "reason")?.Trim();
        if (string.IsNullOrWhiteSpace(text))
        {
            return AgentAnswer.Error("text is needed: the note for the home's memory.");
        }

        if (text.Length > MaxTextLength)
        {
            return AgentAnswer.Error($"text is at most {MaxTextLength} characters.");
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            return AgentAnswer.Error("reason is needed: one sentence on why you suggest it.");
        }

        if (reason.Length > SuggestionAnswer.MaxReasonLength)
        {
            return AgentAnswer.Error($"reason is at most {SuggestionAnswer.MaxReasonLength} characters.");
        }

        // A note about a device is only for a device the agent may see.
        var entityId = AgentArguments.Text(arguments, "entityId")?.Trim();
        if (string.IsNullOrWhiteSpace(entityId))
        {
            entityId = null;
        }

        if (entityId is not null && !context.Covers(entityId))
        {
            return AgentAnswer.OutOfScope(entityId);
        }

        var suggestion = new AgentSuggestion
        {
            AgentId = context.Agent.Id,
            AgentName = context.Agent.Name,
            RunId = context.RunId,
            Kind = AgentSuggestionKinds.Memory,
            Text = text,
            EntityId = entityId,
            Reason = reason,
            TestRun = context.TestRun,
            CreatedUtc = timeProvider.GetUtcNow()
        };

        return await SuggestionAnswer.SaveAsync(suggestions, suggestion, ct);
    }
}
