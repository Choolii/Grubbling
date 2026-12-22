using System.Text.Json;
using Grubbling.Agents;
using Grubbling.HomeModel;
using Grubbling.Llm;
using Grubbling.Reviews;

namespace Grubbling.Rules;

// Asks the AI to turn a conversation into questions, a rule or a goal. The AI gets the home, the recent history of the
// home and the local time. The home comes from the caller, so the model and the validator see the same snapshot.
public sealed class InstructionDrafter(LlmClient llm, HomeClock clock, ReviewHistory history, GetPriceCurveTool? priceCurve = null)
{
    static readonly JsonSerializerOptions ReplyOptions = new(JsonSerializerDefaults.Web);

    // The model is the one the user chose, or the drafting model. The same model answers the retry too.
    public async Task<DraftResult> DraftAsync(ResolvedModel model, IReadOnlyList<ChatMessage> conversation, HomeSnapshot home, CancellationToken ct = default)
    {
        var systemPrompt = await BuildSystemPromptAsync(home, ct);

        // The retry works on a copy, so a broken answer never reaches the stored conversation.
        var messages = conversation.ToList();

        var first = await AskAsync(model, systemPrompt, messages, ct);
        if (first.Draft is not null)
        {
            return first.Draft;
        }

        // Exactly one retry. Models sometimes break the format once, and a second try usually fixes it.
        // More retries would cost money for little gain, so a second failure goes back to the caller.
        messages.Add(ChatMessage.Assistant(first.Reply));
        messages.Add(ChatMessage.User(
            $"Your answer could not be used: {first.Problem}. Answer with only the JSON object in one of the formats described."));

        var second = await AskAsync(model, systemPrompt, messages, ct);
        if (second.Draft is not null)
        {
            return second.Draft;
        }

        throw new DraftFailedException(second.Problem);
    }

    async Task<string> BuildSystemPromptAsync(HomeSnapshot home, CancellationToken ct)
    {
        var localNow = await clock.LocalNowAsync(ct);
        var recent = await history.DescribeAsync(DateOnly.FromDateTime(localNow.DateTime), ct);
        var prompt = DraftPrompt.Build(HomeDescription.Describe(home), localNow, recent);
        var zone = await clock.TryZoneAsync(ct);
        if (priceCurve is null || zone is null)
        {
            return prompt;
        }

        var arguments = JsonSerializer.SerializeToElement(new { end_date = DateOnly.FromDateTime(localNow.DateTime).AddDays(5).ToString("yyyy-MM-dd") });
        var context = new AgentToolContext(new Agent(), zone, "instruction-draft", false, new());
        var curve = await priceCurve.RunAsync(arguments, context, ct);
        return prompt + "\n\nElectricity price curve from get_price_curve. Published prices and forecast estimates have their own units. Use this information to understand the request. The supported instruction formats and validation still apply.\n" + curve;
    }

    async Task<DraftAttempt> AskAsync(ResolvedModel model, string systemPrompt, List<ChatMessage> messages, CancellationToken ct)
    {
        var reply = await llm.CompleteJsonAsync(model, systemPrompt, messages, ct);
        return ReadReply(reply);
    }

    static DraftAttempt ReadReply(string reply)
    {
        var text = ReplyCleaner.Clean(reply);
        if (text.Length == 0)
        {
            return new DraftAttempt(reply, null, "the reply is empty");
        }

        var draft = TryParse(text, out var parseProblem);
        if (draft is null)
        {
            return new DraftAttempt(reply, null, parseProblem);
        }

        var problem = FindShapeProblem(draft);
        if (problem is not null)
        {
            return new DraftAttempt(reply, null, problem);
        }

        return new DraftAttempt(reply, draft, string.Empty);
    }

    // Returns null when the text is not a usable JSON object. The parser's own message goes back to the AI in the
    // retry and to the user on the instruction, so the exact fault is visible to both.
    static DraftResult? TryParse(string text, out string problem)
    {
        try
        {
            var draft = JsonSerializer.Deserialize<DraftResult>(text, ReplyOptions);
            problem = draft is null ? "it is not a JSON object" : string.Empty;
            return draft;
        }
        catch (JsonException ex)
        {
            problem = ex.Message.TrimEnd('.');
            return null;
        }
    }

    // Returns the reason the shape is wrong, or null when the answer has what its kind needs.
    static string? FindShapeProblem(DraftResult draft)
    {
        return draft.Kind switch
        {
            RuleTypes.QuestionsKind => HasQuestion(draft) ? null : "questions needs at least one question",
            RuleTypes.RuleKind => draft.Rule is null ? "rule needs a rule object" : null,
            RuleTypes.GoalKind => draft.Goal is null ? "goal needs a goal object" : null,
            RuleTypes.AdjustmentKind => draft.Adjustment is null ? "adjustment needs an adjustment object" : null,
            RuleTypes.AiDecisionKind => draft.AiDecision is null ? "ai_decision needs an aiDecision object" : null,
            _ => "kind must be questions, rule, goal, adjustment or ai_decision"
        };
    }

    static bool HasQuestion(DraftResult draft)
    {
        return draft.Questions?.Any(question => !string.IsNullOrWhiteSpace(question)) == true;
    }

    sealed record DraftAttempt(string Reply, DraftResult? Draft, string Problem);
}
