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

    // The page shows the choices as buttons, so they are few and short, and so is the question above them.
    public const int MinChoices = 2;
    public const int MaxChoices = 6;
    public const int MaxChoiceLength = 80;
    public const int MaxTextWithChoices = 300;

    public string Description => "Ask the user a question in the chat with this agent. Give choices when the likely answers are few; the user can always write another answer. The answer comes in a later message, so end the run after you have asked.";

    public string Level => AgentToolLevels.Say;

    public JsonElement Parameters { get; } = AgentSchema.Parse("""
        {
          "type": "object",
          "properties": {
            "text": { "type": "string", "description": "One clear, specific question, saying why you ask. At most 2000 characters, or 300 with choices." },
            "choices": { "type": "array", "items": { "type": "string" }, "description": "Optional. 2 to 6 different short answers to pick from, at most 80 characters each. Do not add a choice for another answer." },
            "several": { "type": "boolean", "description": "True when more than one of the choices can be picked." }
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

        var choices = Choices(arguments);
        if (ChoicesProblem(arguments, choices, text) is { } problem)
        {
            return AgentAnswer.Error(problem);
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
            Choices = choices,
            PickSeveral = choices.Count > 0 && AgentArguments.IsTrue(arguments, "several"),
            RunId = context.RunId
        };

        if (!await messages.TryAddQuestionAsync(question, MaxPerRun, ct))
        {
            return AgentAnswer.Error($"This run has asked {MaxPerRun} questions already. Write your summary now.");
        }

        return AgentAnswer.Json(new { ok = true, asked = true });
    }

    static List<string> Choices(JsonElement arguments)
    {
        var given = AgentArguments.Strings(arguments, "choices") ?? [];
        return given.Select(choice => choice.Trim()).ToList();
    }

    // Null when the choices can be shown. No choices at all is fine: then the user writes the answer.
    static string? ChoicesProblem(JsonElement arguments, List<string> choices, string text)
    {
        if (AgentArguments.Has(arguments, "choices") && AgentArguments.Strings(arguments, "choices") is null)
        {
            return "choices is a list of texts.";
        }

        if (choices.Count == 0)
        {
            return null;
        }

        if (choices.Count is < MinChoices or > MaxChoices)
        {
            return $"choices has {MinChoices} to {MaxChoices} answers, or is left out.";
        }

        if (choices.Any(choice => choice.Length is 0 or > MaxChoiceLength))
        {
            return $"Each choice is 1 to {MaxChoiceLength} characters.";
        }

        if (choices.Distinct(StringComparer.OrdinalIgnoreCase).Count() != choices.Count)
        {
            return "The choices must differ.";
        }

        return text.Length > MaxTextWithChoices ? $"text is at most {MaxTextWithChoices} characters when there are choices." : null;
    }
}
