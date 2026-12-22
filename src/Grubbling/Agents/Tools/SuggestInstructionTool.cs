using System.Text.Json;
using Grubbling.Rules;

namespace Grubbling.Agents;

// Proposes a new instruction, or a change to one. The user drafts it with one click on the Home page, and it then goes through
// drafting and checks as any instruction does. Nothing is changed here.
public sealed class SuggestInstructionTool(InstructionStore instructions, AgentSuggestionStore suggestions, TimeProvider timeProvider) : IAgentTool
{
    public const string ToolName = "suggest_instruction";

    // The same as an instruction the user writes, so a change can carry the whole text of a long one.
    public const int MaxTextLength = InstructionService.MaxTextLength;

    public string Name => ToolName;

    public string Description => "Suggest a new instruction, or a change to one, that the user approves with one click.";

    public string Level => AgentToolLevels.Suggest;

    public JsonElement Parameters { get; } = AgentSchema.Parse("""
        {
          "type": "object",
          "properties": {
            "text": { "type": "string", "description": "The instruction as the user would write it, at most 3000 characters. A change gives the whole new text." },
            "instructionId": { "type": "string", "description": "The id of the instruction this changes. Leave it out for a new one." },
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
            return AgentAnswer.Error("text is needed: the instruction as the user would write it.");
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

        // A change must name an instruction that exists. An empty id means a new instruction.
        var instructionId = AgentArguments.Text(arguments, "instructionId")?.Trim();
        if (string.IsNullOrWhiteSpace(instructionId))
        {
            instructionId = null;
        }

        if (instructionId is not null && await instructions.GetAsync(instructionId, ct) is null)
        {
            return AgentAnswer.Error($"No instruction with id '{instructionId}'.");
        }

        var suggestion = new AgentSuggestion
        {
            AgentId = context.Agent.Id,
            AgentName = context.Agent.Name,
            RunId = context.RunId,
            Kind = AgentSuggestionKinds.Instruction,
            Text = text,
            InstructionId = instructionId,
            Reason = reason,
            TestRun = context.TestRun,
            CreatedUtc = timeProvider.GetUtcNow()
        };

        return await SuggestionAnswer.SaveAsync(suggestions, suggestion, ct);
    }
}
