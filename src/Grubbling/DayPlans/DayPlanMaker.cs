using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Grubbling.Llm;

namespace Grubbling.DayPlans;

// Asks the AI for the day plan, once. A bad answer gets one retry with the reason, like the review note does.
// A failed or slow call gives no plan. The caller then goes on with the plan before it (see PlanWithoutAi).
public sealed class DayPlanMaker(LlmClient llm, ProviderStore providers, ILogger<DayPlanMaker> logger)
{
    // Both tries together get this long. A slow model must not hold up the planner for minutes.
    static readonly TimeSpan PlanCap = TimeSpan.FromSeconds(90);

    const string ResourceName = "Grubbling.DayPlan.md";

    static readonly JsonSerializerOptions InputOptions = new(JsonSerializerDefaults.Web);

    static readonly Lazy<string> Prompt = new(LoadPrompt);

    // What the AI said, or why it did not. Plan is null when there is no usable plan, and Failure says why in one sentence.
    public async Task<DayPlanAnswer> WriteAsync(DayPlanInput input, CancellationToken ct)
    {
        var model = await providers.GetForJobAsync(AiJob.Plan, ct);
        if (model is null)
        {
            return new DayPlanAnswer(null, null, NoModel);
        }

        var modelName = $"{model.ProviderName} · {model.Model}";
        var messages = new List<ChatMessage> { ChatMessage.User(JsonSerializer.Serialize(input, InputOptions)) };

        using var cap = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cap.CancelAfter(PlanCap);
        try
        {
            var first = await AskAsync(model, messages, cap.Token);
            if (first.Plan is not null)
            {
                return new DayPlanAnswer(first.Plan, modelName, string.Empty);
            }

            // Exactly one retry. The reason goes back to the AI in plain words, the same way the review note does it.
            messages.Add(ChatMessage.Assistant(first.Reply));
            messages.Add(ChatMessage.User(
                $"Your answer could not be used: {first.Problem}. Answer with only the JSON object in the format described."));

            var second = await AskAsync(model, messages, cap.Token);
            if (second.Plan is not null)
            {
                return new DayPlanAnswer(second.Plan, modelName, string.Empty);
            }

            logger.LogWarning("The day plan could not be used: {Problem}.", second.Problem);
            return new DayPlanAnswer(null, null, Unusable);
        }
        catch (Exception ex) when (IsPlanFailure(ex, ct))
        {
            logger.LogWarning(ex, "Making the day plan did not work. It is tried again when the next plan is due.");
            return new DayPlanAnswer(null, null, NoAnswerText(ex));
        }
    }

    async Task<Attempt> AskAsync(ResolvedModel model, List<ChatMessage> messages, CancellationToken ct)
    {
        var reply = await llm.CompleteJsonAsync(model, Prompt.Value, messages, ct);
        var plan = DayPlanReader.Read(reply, out var problem);
        return new Attempt(reply, plan, problem);
    }

    // The failures that mean the plan did not work: the AI or Home Assistant did not answer, the provider is set up wrong,
    // or the cap ran out. A cancelled pass is not one of them, so it still stops the caller.
    static bool IsPlanFailure(Exception ex, CancellationToken ct)
    {
        if (ex is HttpRequestException or InvalidOperationException)
        {
            return true;
        }

        return ex is OperationCanceledException && !ct.IsCancellationRequested;
    }

    // The failure in one sentence, with what the provider said, so the timeline shows why the plan is missing.
    public static string NoAnswerText(Exception ex)
    {
        if (ex is OperationCanceledException)
        {
            return $"The AI did not answer within {PlanCap.TotalSeconds:0} s.";
        }

        var reason = ShortReason(ex.Message);
        return $"The AI did not answer ({reason}).";
    }

    // The provider's error can be a long JSON body. The start of it is enough to tell a rate limit from a bad key.
    static string ShortReason(string message)
    {
        var oneLine = string.Join(' ', message.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).TrimEnd('.');
        return oneLine.Length <= MaxReasonLength ? oneLine : oneLine[..MaxReasonLength] + "…";
    }

    const int MaxReasonLength = 160;

    static string LoadPrompt()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"The day plan prompt {ResourceName} is missing from the build.");

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    const string NoModel = "No AI model is set for the day plan.";
    const string Unusable = "The AI's answer could not be used.";

    sealed record Attempt(string Reply, ReadPlan? Plan, string Problem);
}

// The AI's plan with the model that made it, or the reason there is none. ModelName is null when there is no plan.
public sealed record DayPlanAnswer(ReadPlan? Plan, string? ModelName, string Failure);
