using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Grubbling.Llm;

namespace Grubbling.Inventory;

// Asks the AI about one batch of the home, or about an answer of the user. A bad answer gets one retry with the reason,
// like the review note does. A failed or slow call gives the reason, and the caller ends the run with it.
public sealed class InventoryWriter(LlmClient llm, ILogger<InventoryWriter> logger)
{
    // Both tries together get this long. A slow model must not hold up the page for minutes.
    static readonly TimeSpan AnswerCap = TimeSpan.FromSeconds(120);

    const string ResourceName = "Grubbling.Inventory.md";

    static readonly JsonSerializerOptions InputOptions = new(JsonSerializerDefaults.Web)
    {
        // A missing value is left out. The AI reads only what the home has, and the input is shorter.
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    static readonly Lazy<string> Prompt = new(LoadPrompt);

    // Result is null when the AI did not answer or its answer could not be used. Problem says why, in plain words.
    public async Task<InventoryWriteResult> WriteAsync(
        ResolvedModel model,
        object input,
        IReadOnlySet<string> knownIds,
        CancellationToken ct)
    {
        var messages = new List<ChatMessage> { ChatMessage.User(JsonSerializer.Serialize(input, InputOptions)) };

        using var cap = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cap.CancelAfter(AnswerCap);
        try
        {
            var first = await AskAsync(model, messages, knownIds, cap.Token);
            if (first.Result is not null)
            {
                return new InventoryWriteResult(first.Result, string.Empty);
            }

            // Exactly one retry. The reason goes back to the AI in plain words, the same way the review note does it.
            messages.Add(ChatMessage.Assistant(first.Reply));
            messages.Add(ChatMessage.User(
                $"Your answer could not be used: {first.Problem}. Answer with only the JSON object in the format described."));

            var second = await AskAsync(model, messages, knownIds, cap.Token);
            if (second.Result is not null)
            {
                return new InventoryWriteResult(second.Result, string.Empty);
            }

            logger.LogWarning("The inventory answer could not be used: {Problem}.", second.Problem);
            return new InventoryWriteResult(null, $"The AI's answer could not be used: {second.Problem}.");
        }
        catch (Exception ex) when (IsFailure(ex, ct))
        {
            logger.LogWarning(ex, "The AI did not answer the inventory.");
            return new InventoryWriteResult(null, FailureText(ex));
        }
    }

    async Task<Attempt> AskAsync(ResolvedModel model, List<ChatMessage> messages, IReadOnlySet<string> knownIds, CancellationToken ct)
    {
        var reply = await llm.CompleteJsonAsync(model, Prompt.Value, messages, ct);
        var result = InventoryReader.Read(reply, knownIds, out var problem);
        return new Attempt(reply, result, problem);
    }

    // The failures that mean the AI did not answer: the provider is set up wrong, it is not reachable, or the cap ran out.
    // A cancelled pass is not one of them, so it still stops the caller.
    static bool IsFailure(Exception ex, CancellationToken ct)
    {
        if (ex is HttpRequestException or InvalidOperationException)
        {
            return true;
        }

        return ex is OperationCanceledException && !ct.IsCancellationRequested;
    }

    static string FailureText(Exception ex)
    {
        if (ex is OperationCanceledException)
        {
            return "The AI took too long to answer.";
        }

        return $"The AI did not answer: {ex.Message}";
    }

    static string LoadPrompt()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"The inventory prompt {ResourceName} is missing from the build.");

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    sealed record Attempt(string Reply, InventoryResult? Result, string Problem);
}

// The checked answer, or null with the reason it could not be used.
public sealed record InventoryWriteResult(InventoryResult? Result, string Problem);
