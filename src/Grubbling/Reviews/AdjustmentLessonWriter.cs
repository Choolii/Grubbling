using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Grubbling.DayPlans;
using Grubbling.Llm;
using Grubbling.Rules;

namespace Grubbling.Reviews;

// Asks the AI what each active adjustment learned from a day, in one call for all of them. The next day plans read the
// lessons. A bad answer gets one retry with the reason, like the review note does. A failed or slow call is only logged:
// the day's facts and note are already kept, and the lessons are not tried again for that day.
public sealed class AdjustmentLessonWriter(
    LlmClient llm,
    ProviderStore providers,
    InstructionStore instructions,
    AdjustmentLessonStore lessons,
    ILogger<AdjustmentLessonWriter> logger)
{
    // Both tries together get this long. A slow model must not hold up the planner for minutes.
    static readonly TimeSpan LessonCap = TimeSpan.FromSeconds(90);

    const string ResourceName = "Grubbling.AdjustmentLessons.md";

    static readonly JsonSerializerOptions InputOptions = new(JsonSerializerDefaults.Web);

    static readonly Lazy<string> Prompt = new(LoadPrompt);

    // remade is true for "Make it now". Then the same day is learned again, but an older day never overwrites lessons
    // that were learned from a newer one. temperatures is the device's own temperature of the day, read by the review runner.
    public async Task WriteAsync(
        DayReview review,
        string timeline,
        IReadOnlyDictionary<string, Dictionary<string, HourTemperature>> temperatures,
        bool remade,
        CancellationToken ct)
    {
        var day = review.Day;
        var all = await instructions.ListAsync(ct);
        var books = await lessons.LoadAsync(ct);
        var due = all
            .Where(instruction => instruction.Status == InstructionStatus.Active && instruction.Adjustment is not null)
            .Where(instruction => IsDue(books, instruction.Id, day, remade))
            .ToList();

        if (due.Count == 0)
        {
            return;
        }

        var model = await providers.GetForJobAsync(AiJob.Review, ct);
        if (model is null)
        {
            return;
        }

        var current = due.ToDictionary(instruction => instruction.Id, instruction => CurrentOf(books, instruction.Id));
        var input = AdjustmentLessonInput.Make(review, timeline, due, current, temperatures);
        var messages = new List<ChatMessage> { ChatMessage.User(JsonSerializer.Serialize(input, InputOptions)) };

        using var cap = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cap.CancelAfter(LessonCap);
        try
        {
            var learned = await LearnAsync(model, messages, current, day, cap.Token);
            if (learned is null)
            {
                return;
            }

            // An adjustment the AI left out keeps its lessons. Every adjustment in the input gets the day, so it is not learned twice.
            var saved = current.Keys.ToDictionary(id => id, id => learned.GetValueOrDefault(id) ?? current[id]);
            var ids = all.Select(instruction => instruction.Id).ToHashSet();
            await lessons.SaveDayAsync(day, saved, ids, ct);
        }
        catch (Exception ex) when (IsLessonFailure(ex, ct))
        {
            logger.LogWarning(ex, "Learning from {Day} did not work, so the adjustments learn nothing from it. It is not tried again.", day);
        }
    }

    // A day is learned from when it is newer than the last day learned from. A remade day may be the same day again,
    // but never an older one.
    static bool IsDue(List<AdjustmentLessonBook> books, string instructionId, DateOnly day, bool remade)
    {
        var last = books.FirstOrDefault(item => item.InstructionId == instructionId)?.LastDay ?? DateOnly.MinValue;
        return remade ? day >= last : day > last;
    }

    static List<AdjustmentLesson> CurrentOf(List<AdjustmentLessonBook> books, string instructionId)
    {
        return books.FirstOrDefault(item => item.InstructionId == instructionId)?.Lessons ?? [];
    }

    // The lessons the AI gave, or null when no usable answer came, after the one retry. Null is logged once.
    async Task<Dictionary<string, List<AdjustmentLesson>>?> LearnAsync(
        ResolvedModel model,
        List<ChatMessage> messages,
        Dictionary<string, List<AdjustmentLesson>> current,
        DateOnly day,
        CancellationToken ct)
    {
        var first = await AskAsync(model, messages, current, day, ct);
        if (first.Learned is not null)
        {
            return first.Learned;
        }

        // Exactly one retry. The reason goes back to the AI in plain words, the same way the note does it.
        messages.Add(ChatMessage.Assistant(first.Reply));
        messages.Add(ChatMessage.User(
            $"Your answer could not be used: {first.Problem}. Answer with only the JSON object in the format described."));

        var second = await AskAsync(model, messages, current, day, ct);
        if (second.Learned is not null)
        {
            return second.Learned;
        }

        logger.LogWarning("The lessons of {Day} could not be used, so the adjustments learn nothing from it: {Problem}.", day, second.Problem);
        return null;
    }

    async Task<Attempt> AskAsync(
        ResolvedModel model,
        List<ChatMessage> messages,
        Dictionary<string, List<AdjustmentLesson>> current,
        DateOnly day,
        CancellationToken ct)
    {
        var reply = await llm.CompleteJsonAsync(model, Prompt.Value, messages, ct);
        var learned = AdjustmentLessonReader.Read(reply, current, day, out var problem);
        return new Attempt(reply, learned, problem);
    }

    // The failures that mean the lessons did not work: the AI or Home Assistant did not answer, the provider is set up wrong,
    // or the cap ran out. A cancelled pass is not one of them, so it still stops the caller.
    static bool IsLessonFailure(Exception ex, CancellationToken ct)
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
            ?? throw new InvalidOperationException($"The lessons prompt {ResourceName} is missing from the build.");

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    sealed record Attempt(string Reply, Dictionary<string, List<AdjustmentLesson>>? Learned, string Problem);
}
