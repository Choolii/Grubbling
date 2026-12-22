using System.Text.Json;
using Grubbling.HomeModel;

namespace Grubbling.Agents;

// Proposes a line for a handbook, such as "Turn it on with set_hvac_mode before setting the temperature". The user adds it
// with one click on the Home page, and from then on the day plan, the drafter and the agents read it. Nothing is saved here.
public sealed class SuggestHandbookTool(HandbookStore handbooks, AgentSuggestionStore suggestions, TimeProvider timeProvider) : IAgentTool
{
    public const string ToolName = "suggest_handbook";

    public string Name => ToolName;

    public string Description =>
        "Suggest a line for a handbook (see get_memory): a fact about how the things in it work together, which the user adds with one click.";

    public string Level => AgentToolLevels.Suggest;

    public JsonElement Parameters { get; } = AgentSchema.Parse("""
        {
          "type": "object",
          "properties": {
            "handbookId": { "type": "string", "description": "The id of the handbook, from get_memory" },
            "text": { "type": "string", "description": "The line, at most 300 characters" },
            "reason": { "type": "string", "description": "What showed it, in one sentence, at most 200 characters" }
          },
          "required": ["handbookId", "text", "reason"]
        }
        """);

    public async Task<string> RunAsync(JsonElement arguments, AgentToolContext context, CancellationToken ct)
    {
        var handbookId = AgentArguments.Text(arguments, "handbookId")?.Trim();
        var text = AgentArguments.Text(arguments, "text")?.Trim();
        var reason = AgentArguments.Text(arguments, "reason")?.Trim();

        var handbook = string.IsNullOrEmpty(handbookId) ? null : await handbooks.GetAsync(handbookId, ct);
        if (handbook is null || !handbook.Parts.Any(part => context.Covers(part.EntityId)))
        {
            return AgentAnswer.Error("handbookId must be the id of a handbook from get_memory.");
        }

        var problem = HandbookChecks.NoteProblem(text);
        if (problem is not null)
        {
            return AgentAnswer.Error(problem);
        }

        if (string.IsNullOrWhiteSpace(reason) || reason.Length > SuggestionAnswer.MaxReasonLength)
        {
            return AgentAnswer.Error($"reason is needed, at most {SuggestionAnswer.MaxReasonLength} characters: what showed it.");
        }

        var suggestion = new AgentSuggestion
        {
            AgentId = context.Agent.Id,
            AgentName = context.Agent.Name,
            RunId = context.RunId,
            Kind = AgentSuggestionKinds.Handbook,
            Text = text!,
            HandbookId = handbook.Id,
            HandbookName = handbook.Name,
            Reason = reason,
            TestRun = context.TestRun,
            CreatedUtc = timeProvider.GetUtcNow()
        };

        return await SuggestionAnswer.SaveAsync(suggestions, suggestion, ct);
    }
}
