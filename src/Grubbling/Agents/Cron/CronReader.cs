using System.Text.Json;
using Grubbling.Llm;

namespace Grubbling.Agents;

// Reads the AI's answer for a cron expression. The text is cleaned and parsed, the cron is trimmed, and the explanation is
// cut, so the page never shows a long answer. Pure: a bad answer is reported with its reason, and the caller decides what to do.
public static class CronReader
{
    public const int MaxExplanationLength = 200;

    static readonly JsonSerializerOptions ReplyOptions = new(JsonSerializerDefaults.Web);

    // Null, with the reason in problem, when the text is not a JSON object.
    public static CronAnswer? Read(string reply, out string problem)
    {
        var text = ReplyCleaner.Clean(reply);
        if (text.Length == 0)
        {
            problem = "the reply is empty";
            return null;
        }

        var parsed = TryParse(text, out problem);
        if (parsed is null)
        {
            return null;
        }

        var cron = Trimmed(parsed.Cron);
        var aiProblem = Trimmed(parsed.Problem);

        // An answer with neither an expression nor a reason gives the user nothing, so it is said plainly.
        if (cron is null && aiProblem is null)
        {
            aiProblem = "The AI gave no expression and no reason.";
        }

        var explanation = Trimmed(parsed.Explanation) ?? string.Empty;
        return new CronAnswer(cron, Cut(explanation), aiProblem);
    }

    // Returns null when the text is not a JSON object. The parser's own message goes back to the AI in the retry.
    static CronReply? TryParse(string text, out string problem)
    {
        try
        {
            var parsed = JsonSerializer.Deserialize<CronReply>(text, ReplyOptions);
            problem = parsed is null ? "it is not a JSON object" : string.Empty;
            return parsed;
        }
        catch (JsonException ex)
        {
            problem = ex.Message.TrimEnd('.');
            return null;
        }
    }

    static string? Trimmed(string? text)
    {
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    static string Cut(string text)
    {
        return text.Length <= MaxExplanationLength ? text : text[..MaxExplanationLength];
    }

    // The shape the AI is asked for. Missing fields are null.
    public sealed class CronReply
    {
        public string? Cron { get; set; }

        public string? Explanation { get; set; }

        public string? Problem { get; set; }
    }
}
