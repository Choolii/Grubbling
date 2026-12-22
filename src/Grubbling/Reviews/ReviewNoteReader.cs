using System.Text.Json;
using Grubbling.Llm;

namespace Grubbling.Reviews;

// Reads the AI's answer for a day's note. Code checks the shape and cuts the lengths, so the AI's text is never shown
// unchecked. An id the AI made up is dropped, so a suggestion never points at an instruction that is not there. Pure.
public static class ReviewNoteReader
{
    public const int MaxNoteLength = 500;

    public const int MaxSuggestionLength = 300;

    public const int MaxSuggestions = 3;

    static readonly JsonSerializerOptions ReplyOptions = new(JsonSerializerDefaults.Web);

    // Returns the note, or null with the reason in problem. The reason goes back to the AI in the retry.
    public static DailyNote? Read(string reply, IReadOnlySet<string> activeIds, out string problem)
    {
        var text = ReplyCleaner.Clean(reply);
        if (text.Length == 0)
        {
            problem = "the reply is empty";
            return null;
        }

        var answer = TryParse(text, out problem);
        if (answer is null)
        {
            return null;
        }

        var note = answer.Note?.Trim();
        if (string.IsNullOrEmpty(note))
        {
            problem = "note needs a short text";
            return null;
        }

        problem = string.Empty;
        return new DailyNote(Cut(note, MaxNoteLength), Suggestions(answer, activeIds));
    }

    // Returns null when the text is not a JSON object. The parser's own message goes back to the AI in the retry.
    static ReviewNoteReply? TryParse(string text, out string problem)
    {
        try
        {
            var answer = JsonSerializer.Deserialize<ReviewNoteReply>(text, ReplyOptions);
            problem = answer is null ? "it is not a JSON object" : string.Empty;
            return answer;
        }
        catch (JsonException ex)
        {
            problem = ex.Message.TrimEnd('.');
            return null;
        }
    }

    // Empty suggestions are dropped first, so the limit counts only the ones that can be shown.
    static List<ReviewSuggestion> Suggestions(ReviewNoteReply answer, IReadOnlySet<string> activeIds)
    {
        return (answer.Suggestions ?? [])
            .Where(suggestion => suggestion is not null && !string.IsNullOrWhiteSpace(suggestion.Text))
            .Take(MaxSuggestions)
            .Select(suggestion => new ReviewSuggestion(
                Cut(suggestion!.Text!.Trim(), MaxSuggestionLength),
                KnownId(suggestion.InstructionId, activeIds)))
            .ToList();
    }

    static string? KnownId(string? id, IReadOnlySet<string> activeIds)
    {
        return id is not null && activeIds.Contains(id) ? id : null;
    }

    static string Cut(string text, int max)
    {
        return text.Length <= max ? text : text[..max];
    }
}

// The shape the prompt asks for. The lists and texts may be left out, so each one is checked after reading.
public sealed class ReviewNoteReply
{
    public string? Note { get; set; }

    public List<ReviewSuggestionReply?>? Suggestions { get; set; }
}

public sealed class ReviewSuggestionReply
{
    public string? Text { get; set; }

    public string? InstructionId { get; set; }
}
