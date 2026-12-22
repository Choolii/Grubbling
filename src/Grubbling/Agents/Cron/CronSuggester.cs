using System.Reflection;
using Grubbling.Llm;

namespace Grubbling.Agents;

// Asks the AI for the cron expression of a sentence the user wrote. An expression that does not parse gets one retry, with
// the reason, the same as the other AI writers. The checks after the answer are code's, not the AI's.
public sealed class CronSuggester(LlmClient llm)
{
    // The most the AI may take to answer, both tries together. A slow model must not hold the page for minutes.
    const int MaxAnswerSeconds = 30;

    const string ResourceName = "Grubbling.Cron.md";

    static readonly Lazy<string> Prompt = new(LoadPrompt);

    // Returns the answer with the problem filled in: the AI's own problem, or the reason the expression cannot run.
    // Throws CronAnswerException when the AI's answer is not JSON at all.
    public async Task<CronAnswer> SuggestAsync(ResolvedModel model, string text, TimeZoneInfo zone, DateTimeOffset nowUtc, CancellationToken ct)
    {
        using var cap = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cap.CancelAfter(TimeSpan.FromSeconds(Math.Min(model.TimeoutSeconds, MaxAnswerSeconds)));

        var messages = new List<ChatMessage> { ChatMessage.User(text) };
        var first = await AskAsync(model, messages, cap.Token);
        var answer = first.Answer;

        // Exactly one retry, and only for an expression that does not parse. The reason goes back in plain words.
        var brokenReason = BrokenExpressionReason(first.Answer);
        if (brokenReason is not null)
        {
            messages.Add(ChatMessage.Assistant(first.Reply));
            messages.Add(ChatMessage.User(
                $"Your expression could not be used: {brokenReason}. Answer with only the JSON object in the format described."));

            answer = (await AskAsync(model, messages, cap.Token)).Answer;
        }

        return WithProblem(answer, zone, nowUtc);
    }

    async Task<Attempt> AskAsync(ResolvedModel model, List<ChatMessage> messages, CancellationToken ct)
    {
        var reply = await llm.CompleteJsonAsync(model, Prompt.Value, messages, ct);
        var answer = CronReader.Read(reply, out var readProblem);
        if (answer is null)
        {
            throw new CronAnswerException($"The AI's answer could not be used: {readProblem}.");
        }

        return new Attempt(reply, answer);
    }

    // The reason a cron the AI wrote does not parse, without its final full stop so the retry sentence reads cleanly.
    // Null when there is no cron, or when it parses: only a cron that does not parse is asked about again.
    static string? BrokenExpressionReason(CronAnswer answer)
    {
        if (answer.Cron is null || CronRules.TryParse(answer.Cron, out _, out var problem))
        {
            return null;
        }

        return problem.TrimEnd('.');
    }

    // The AI's own problem wins, since the AI knows why it could not say it. Otherwise the cron is checked here,
    // without the agent's cap: the cap is shown to the user, not refused.
    static CronAnswer WithProblem(CronAnswer answer, TimeZoneInfo zone, DateTimeOffset nowUtc)
    {
        var problem = answer.Problem ?? CronRules.FindProblem(answer.Cron, null, zone, nowUtc);
        return answer with { Problem = problem };
    }

    static string LoadPrompt()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"The cron prompt {ResourceName} is missing from the build.");

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    sealed record Attempt(string Reply, CronAnswer Answer);
}
