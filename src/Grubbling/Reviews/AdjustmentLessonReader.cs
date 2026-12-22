using System.Text.Json;
using Grubbling.DayPlans;
using Grubbling.Llm;

namespace Grubbling.Reviews;

// Reads the AI's lessons for the adjustments. Code checks the shape and cuts the lengths, so the AI's text is kept only
// as far as it is short and plain. An id the AI made up is not trusted: it gets a new id. Pure.
public static class AdjustmentLessonReader
{
    static readonly JsonSerializerOptions ReplyOptions = new(JsonSerializerDefaults.Web);

    // current holds the adjustments that were in the input, each with its lessons now. An adjustment that is not in it is ignored.
    // Returns the new lessons of each adjustment the AI answered, or null with the reason in problem. The reason goes back to the AI.
    public static Dictionary<string, List<AdjustmentLesson>>? Read(
        string reply,
        IReadOnlyDictionary<string, List<AdjustmentLesson>> current,
        DateOnly day,
        out string problem)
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

        if (answer.Adjustments is null)
        {
            problem = "adjustments needs a list";
            return null;
        }

        problem = string.Empty;
        var learned = new Dictionary<string, List<AdjustmentLesson>>();
        foreach (var adjustment in answer.Adjustments)
        {
            AddAdjustment(learned, adjustment, current, day);
        }

        return learned;
    }

    // Returns null when the text is not a JSON object. The parser's own message goes back to the AI in the retry.
    static AdjustmentLessonReply? TryParse(string text, out string problem)
    {
        try
        {
            var answer = JsonSerializer.Deserialize<AdjustmentLessonReply>(text, ReplyOptions);
            problem = answer is null ? "it is not a JSON object" : string.Empty;
            return answer;
        }
        catch (JsonException ex)
        {
            problem = ex.Message.TrimEnd('.');
            return null;
        }
    }

    // An entry without an id, an id that was not in the input, or an id given twice is skipped.
    static void AddAdjustment(
        Dictionary<string, List<AdjustmentLesson>> learned,
        AdjustmentLessonsReply? adjustment,
        IReadOnlyDictionary<string, List<AdjustmentLesson>> current,
        DateOnly day)
    {
        if (adjustment is null || adjustment.InstructionId is null)
        {
            return;
        }

        var instructionId = adjustment.InstructionId;
        if (!current.TryGetValue(instructionId, out var before) || learned.ContainsKey(instructionId))
        {
            return;
        }

        learned[instructionId] = LessonsOf(adjustment.Lessons ?? [], before, day);
    }

    // Empty, repeated and extra lessons are dropped, so an adjustment keeps at most six short ones.
    static List<AdjustmentLesson> LessonsOf(List<LessonReply?> written, List<AdjustmentLesson> before, DateOnly day)
    {
        var kept = new List<AdjustmentLesson>();
        var usedIds = new HashSet<string>();
        foreach (var lesson in written)
        {
            var text = Cut((lesson?.Text ?? string.Empty).Trim(), AdjustmentLessonStore.MaxLength);
            if (text.Length == 0 || kept.Any(item => item.Text == text))
            {
                continue;
            }

            if (kept.Count >= AdjustmentLessonStore.MaxPerAdjustment)
            {
                break;
            }

            kept.Add(LessonOf(text, lesson?.Id, before, day, usedIds));
        }

        return kept;
    }

    // A lesson that the AI names with an id it had keeps its id. Its learned day is kept too, unless its text changed.
    // A new lesson, or an id the AI made up, gets a new id and today's day.
    static AdjustmentLesson LessonOf(string text, string? id, List<AdjustmentLesson> before, DateOnly day, HashSet<string> usedIds)
    {
        var old = before.FirstOrDefault(item => item.Id == id && !usedIds.Contains(item.Id));
        if (old is null)
        {
            return new AdjustmentLesson(NewId(), text, day);
        }

        usedIds.Add(old.Id);
        return old.Text == text ? old : new AdjustmentLesson(old.Id, text, day);
    }

    static string NewId()
    {
        return Guid.NewGuid().ToString("N")[..8];
    }

    static string Cut(string text, int max)
    {
        return text.Length <= max ? text : text[..max];
    }
}

// The shape the prompt asks for. The lists and texts may be left out, so each one is checked after reading.
public sealed class AdjustmentLessonReply
{
    public List<AdjustmentLessonsReply?>? Adjustments { get; set; }
}

public sealed class AdjustmentLessonsReply
{
    public string? InstructionId { get; set; }

    public List<LessonReply?>? Lessons { get; set; }
}

public sealed class LessonReply
{
    public string? Id { get; set; }

    public string? Text { get; set; }
}
