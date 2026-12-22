using System.Text.Json;
using Grubbling.Llm;

namespace Grubbling.DayPlans;

// Reads the AI's answer for the day plan. Code checks the shape and cuts the lengths, so the AI's text is never shown
// unchecked. A missing step field is not a failed answer: the checks strike that step with the reason. Pure.
public static class DayPlanReader
{
    public const int MaxOutlookLength = 300;

    public const int MaxReasonLength = 200;

    static readonly JsonSerializerOptions ReplyOptions = new(JsonSerializerDefaults.Web);

    // Returns the plan, or null with the reason in problem. The reason goes back to the AI in the retry.
    public static ReadPlan? Read(string reply, out string problem)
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

        var outlook = answer.Outlook?.Trim();
        if (string.IsNullOrEmpty(outlook))
        {
            problem = "outlook needs a short text";
            return null;
        }

        problem = string.Empty;
        return new ReadPlan(Cut(outlook, MaxOutlookLength), Steps(answer), Watch(answer), Periods(answer));
    }

    // Returns null when the text is not a JSON object. The parser's own message goes back to the AI in the retry.
    static DayPlanReply? TryParse(string text, out string problem)
    {
        try
        {
            var answer = JsonSerializer.Deserialize<DayPlanReply>(text, ReplyOptions);
            problem = answer is null ? "it is not a JSON object" : string.Empty;
            return answer;
        }
        catch (JsonException ex)
        {
            problem = ex.Message.TrimEnd('.');
            return null;
        }
    }

    // An empty entry in the list is no step at all, so it is dropped rather than struck.
    static List<ReadStep> Steps(DayPlanReply answer)
    {
        return (answer.Steps ?? [])
            .Where(step => step is not null)
            .Select(step => new ReadStep(
                InstructionId: Trimmed(step!.InstructionId),
                Date: Trimmed(step.Date),
                Start: Trimmed(step.Start),
                End: Trimmed(step.End),
                Value: step.Value,
                Reason: Short(step.Reason, MaxReasonLength)))
            .ToList();
    }

    static List<ReadWatch> Watch(DayPlanReply answer)
    {
        return (answer.Watch ?? [])
            .Where(item => item is not null)
            .Select(item => new ReadWatch(
                EntityId: Trimmed(item!.EntityId),
                Below: item.Below,
                Above: item.Above,
                Reason: Short(item.Reason, MaxReasonLength)))
            .ToList();
    }

    // An empty entry is no period at all, so it is dropped here. The checks drop the rest.
    static List<ReadPeriod> Periods(DayPlanReply answer)
    {
        return (answer.Periods ?? [])
            .Where(period => period is not null)
            .Select(period => new ReadPeriod(
                Date: Trimmed(period!.Date),
                Start: Trimmed(period.Start),
                End: Trimmed(period.End),
                Kind: Trimmed(period.Kind)))
            .ToList();
    }

    // Blank counts as missing, so the checks see one kind of missing.
    static string? Trimmed(string? text)
    {
        var trimmed = text?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    static string Short(string? text, int max)
    {
        return Cut(text?.Trim() ?? string.Empty, max);
    }

    static string Cut(string text, int max)
    {
        return text.Length <= max ? text : text[..max];
    }
}
