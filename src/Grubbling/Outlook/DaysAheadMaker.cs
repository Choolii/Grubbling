using System.Reflection;
using System.Text.Json;
using Grubbling.Llm;

namespace Grubbling.Outlook;

// Asks the AI, with the day plan's model, for its look at the coming days. A bad answer gets one retry with the reason,
// as the day plan does. A failed or slow call gives no look, and the caller says why.
public sealed class DaysAheadMaker(LlmClient llm, ProviderStore providers, ILogger<DaysAheadMaker> logger)
{
    static readonly TimeSpan Cap = TimeSpan.FromSeconds(90);

    const string ResourceName = "Grubbling.DaysAhead.md";

    static readonly JsonSerializerOptions InputOptions = new(JsonSerializerDefaults.Web);

    static readonly Lazy<string> Prompt = new(LoadPrompt);

    public async Task<DaysAheadAnswer> WriteAsync(DaysAheadInput input, DaysAheadSpan span, CancellationToken ct)
    {
        var model = await providers.GetForJobAsync(AiJob.Plan, ct);
        if (model is null)
        {
            return new DaysAheadAnswer(null, null, "No AI model is set for the day plan, so the coming days are not looked at.");
        }

        var messages = new List<ChatMessage> { ChatMessage.User(JsonSerializer.Serialize(input, InputOptions)) };
        using var cap = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cap.CancelAfter(Cap);
        try
        {
            var first = await AskAsync(model, messages, span, cap.Token);
            if (first.Read is not null)
            {
                return new DaysAheadAnswer(first.Read, NameOf(model), string.Empty);
            }

            messages.Add(ChatMessage.Assistant(first.Reply));
            messages.Add(ChatMessage.User(
                $"Your answer could not be used: {first.Problem}. Answer with only the JSON object in the format described."));

            var second = await AskAsync(model, messages, span, cap.Token);
            if (second.Read is not null)
            {
                return new DaysAheadAnswer(second.Read, NameOf(model), string.Empty);
            }

            logger.LogWarning("The look at the coming days could not be used: {Problem}.", second.Problem);
            return new DaysAheadAnswer(null, null, "The AI's answer could not be used, so the coming days are not looked at until later.");
        }
        catch (Exception ex) when (IsFailure(ex, ct))
        {
            logger.LogWarning(ex, "Looking at the coming days did not work.");
            return new DaysAheadAnswer(null, null, "The AI did not answer, so the coming days are not looked at until later.");
        }
    }

    async Task<Attempt> AskAsync(ResolvedModel model, List<ChatMessage> messages, DaysAheadSpan span, CancellationToken ct)
    {
        var reply = await llm.CompleteJsonAsync(model, Prompt.Value, messages, ct);
        var read = DaysAheadReader.Read(reply, span.FirstDay, span.LastDay, span.LastPriceDay, out var problem);
        return new Attempt(reply, read, problem);
    }

    static string NameOf(ResolvedModel model)
    {
        return $"{model.ProviderName} · {model.Model}";
    }

    // A cancelled pass is not a failure, so it still stops the caller. The cap running out is one.
    static bool IsFailure(Exception ex, CancellationToken ct)
    {
        if (ex is HttpRequestException or InvalidOperationException)
        {
            return true;
        }

        return ex is OperationCanceledException && !ct.IsCancellationRequested;
    }

    static string LoadPrompt()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"The prompt {ResourceName} is missing from the build.");

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    sealed record Attempt(string Reply, ReadDaysAhead? Read, string Problem);
}

// The days the AI may write about: from today to the last forecast day. A day up to LastPriceDay has published prices.
public sealed record DaysAheadSpan(DateOnly FirstDay, DateOnly LastDay, DateOnly LastPriceDay);

// The AI's look with the model that made it, or why there is none. Read is null when there is none.
public sealed record DaysAheadAnswer(ReadDaysAhead? Read, string? ModelName, string Failure);
