using System.Text.Json;

namespace Grubbling.Agents;

// Asks the user one question in the chat with the agent. The question is posted as a message the user answers in the chat.
// Nothing in the home changes. A test run posts nothing.
public sealed class AskUserTool(AgentMessageStore messages, TimeProvider timeProvider) : IAgentTool
{
    public const string ToolName = "ask_user";

    // The most questions one run may ask, so the user is not flooded with them.
    public const int MaxPerRun = 2;

    public string Name => ToolName;

    public string Description => "Ask the user a question, which the user answers in the chat with this agent.";

    public string Level => AgentToolLevels.Say;

    public JsonElement Parameters { get; } = AgentSchema.Parse("""
        {
          "type": "object",
          "properties": {
            "text": { "type": "string", "description": "One clear, specific question, saying why you ask. At most 2000 characters." }
          },
          "required": ["text"]
        }
        """);

    public async Task<string> RunAsync(JsonElement arguments, AgentToolContext context, CancellationToken ct)
    {
        var text = AgentArguments.Text(arguments, "text")?.Trim();
        if (string.IsNullOrWhiteSpace(text))
        {
            return AgentAnswer.Error("text is needed: the question for the user.");
        }

        if (text.Length > AgentMessageRules.MaxLength)
        {
            return AgentAnswer.Error($"text is at most {AgentMessageRules.MaxLength} characters.");
        }

        if (context.TestRun)
        {
            return AgentAnswer.Json(new { ok = true, testRun = true });
        }

        var question = new AgentMessage
        {
            AgentId = context.Agent.Id,
            From = AgentMessageFrom.Agent,
            Text = text,
            TimeUtc = timeProvider.GetUtcNow(),
            IsQuestion = true,
            RunId = context.RunId
        };

        if (!await messages.TryAddQuestionAsync(question, MaxPerRun, ct))
        {
            return AgentAnswer.Error($"This run has asked {MaxPerRun} questions already. Write your summary now.");
        }

        return AgentAnswer.Json(new { ok = true, asked = true });
    }
}
