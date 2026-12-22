using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Grubbling.Llm;

namespace Grubbling.Reviews;

// Asks the AI for a day's note and suggestions, once. A bad answer gets one retry with the reason, like the learner does.
// A failed or slow call is only logged: the day's facts are already kept, and the note is not tried again for that day.
public sealed class ReviewNoteWriter(LlmClient llm, ProviderStore providers, ILogger<ReviewNoteWriter> logger)
{
    // Both tries together get this long. A slow model must not hold up the planner for minutes.
    static readonly TimeSpan NoteCap = TimeSpan.FromSeconds(90);

    const string ResourceName = "Grubbling.DailyReview.md";

    static readonly JsonSerializerOptions InputOptions = new(JsonSerializerDefaults.Web);

    static readonly Lazy<string> Prompt = new(LoadPrompt);

    // Null when there is no AI for the review job, when the answer could not be used, or when the call failed.
    public async Task<DailyNote?> WriteAsync(DateOnly day, ReviewNoteInput input, CancellationToken ct)
    {
        var model = await providers.GetForJobAsync(AiJob.Review, ct);
        if (model is null)
        {
            return null;
        }

        var activeIds = input.ActiveInstructions.Select(active => active.Id).ToHashSet();
        var messages = new List<ChatMessage> { ChatMessage.User(JsonSerializer.Serialize(input, InputOptions)) };

        using var cap = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cap.CancelAfter(NoteCap);
        try
        {
            var first = await AskAsync(model, messages, activeIds, cap.Token);
            if (first.Note is not null)
            {
                return first.Note;
            }

            // Exactly one retry. The reason goes back to the AI in plain words, the same way the drafter does it.
            messages.Add(ChatMessage.Assistant(first.Reply));
            messages.Add(ChatMessage.User(
                $"Your answer could not be used: {first.Problem}. Answer with only the JSON object in the format described."));

            var second = await AskAsync(model, messages, activeIds, cap.Token);
            if (second.Note is not null)
            {
                return second.Note;
            }

            logger.LogWarning("The daily review of {Day} could not be used, so it has no note: {Problem}.", day, second.Problem);
            return null;
        }
        catch (Exception ex) when (IsNoteFailure(ex, ct))
        {
            logger.LogWarning(ex, "Writing the daily review note for {Day} did not work, so the review has no note. It is not tried again.", day);
            return null;
        }
    }

    async Task<Attempt> AskAsync(ResolvedModel model, List<ChatMessage> messages, HashSet<string> activeIds, CancellationToken ct)
    {
        var reply = await llm.CompleteJsonAsync(model, Prompt.Value, messages, ct);
        var note = ReviewNoteReader.Read(reply, activeIds, out var problem);
        return new Attempt(reply, note, problem);
    }

    // The failures that mean the note did not work: the AI or Home Assistant did not answer, the provider is set up wrong,
    // or the cap ran out. A cancelled pass is not one of them, so it still stops the caller.
    static bool IsNoteFailure(Exception ex, CancellationToken ct)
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
            ?? throw new InvalidOperationException($"The review prompt {ResourceName} is missing from the build.");

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    sealed record Attempt(string Reply, DailyNote? Note, string Problem);
}
