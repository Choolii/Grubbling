using System.Globalization;
using System.Text.Json;
using Grubbling.Llm;

namespace Grubbling.Outlook;

// Reads the AI's look at the coming days and checks it. A day with a date outside the days it was given, a kind it does
// not know, or a date it already wrote is dropped. The texts are cut, so the AI's text is never shown unchecked. Pure.
public static class DaysAheadReader
{
    public const int MaxSummaryLength = 300;

    public const int MaxNoteLength = 200;

    static readonly JsonSerializerOptions ReplyOptions = new(JsonSerializerDefaults.Web);

    // Returns the summary and the kept days, or null with the reason in problem. The reason goes back to the AI in the retry.
    // The days may be from firstDay to lastDay. A day up to lastPriceDay has published prices.
    public static ReadDaysAhead? Read(string reply, DateOnly firstDay, DateOnly lastDay, DateOnly lastPriceDay, out string problem)
    {
        var answer = TryParse(ReplyCleaner.Clean(reply), out problem);
        if (answer is null)
        {
            return null;
        }

        var summary = answer.Summary?.Trim();
        if (string.IsNullOrEmpty(summary))
        {
            problem = "summary needs a short text";
            return null;
        }

        var days = new List<DayAhead>();
        foreach (var day in answer.Days ?? [])
        {
            var kept = Keep(day, firstDay, lastDay, lastPriceDay);
            if (kept is not null && days.All(other => other.Date != kept.Date))
            {
                days.Add(kept);
            }
        }

        problem = string.Empty;
        return new ReadDaysAhead(Cut(summary, MaxSummaryLength), days.OrderBy(day => day.Date).ToList());
    }

    static DaysAheadReply? TryParse(string text, out string problem)
    {
        if (text.Length == 0)
        {
            problem = "the reply is empty";
            return null;
        }

        try
        {
            var answer = JsonSerializer.Deserialize<DaysAheadReply>(text, ReplyOptions);
            problem = answer is null ? "it is not a JSON object" : string.Empty;
            return answer;
        }
        catch (JsonException ex)
        {
            problem = ex.Message.TrimEnd('.');
            return null;
        }
    }

    static DayAhead? Keep(DayAheadReply? day, DateOnly firstDay, DateOnly lastDay, DateOnly lastPriceDay)
    {
        if (day is null || !DayAheadKinds.IsKnown(day.Kind?.Trim()))
        {
            return null;
        }

        if (!DateOnly.TryParseExact(day.Date?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            return null;
        }

        if (date < firstDay || date > lastDay)
        {
            return null;
        }

        var published = date <= lastPriceDay;
        var note = Cut(day.Note?.Trim() ?? string.Empty, MaxNoteLength);
        return new DayAhead(date, day.Kind!.Trim(), note, published || day.Sure != false, published);
    }

    static string Cut(string text, int max)
    {
        return text.Length <= max ? text : text[..max];
    }
}

// The summary and the days that were kept, in date order.
public sealed record ReadDaysAhead(string Summary, List<DayAhead> Days);

// The shape the prompt asks for. Every field may be left out, so each one is checked after reading.
public sealed class DaysAheadReply
{
    public string? Summary { get; set; }

    public List<DayAheadReply?>? Days { get; set; }
}

public sealed class DayAheadReply
{
    public string? Date { get; set; }

    public string? Kind { get; set; }

    public string? Note { get; set; }

    public bool? Sure { get; set; }
}
