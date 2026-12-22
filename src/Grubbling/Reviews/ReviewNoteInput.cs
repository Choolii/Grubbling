using Grubbling.Rules;

namespace Grubbling.Reviews;

// What the AI reads to write a day's note: the day's facts, the day's timeline, the week before it, the week summaries and
// the running instructions. Built by code and sent as JSON. Pure.
public sealed record ReviewNoteInput(
    DayReview Yesterday,
    string Timeline,
    List<RecentDay> RecentDays,
    List<WeekSummary> Weeks,
    List<ActiveInstruction> ActiveInstructions)
{
    // The seven days before the review's day are given as score and note only. The day's facts are already in full.
    const int RecentCount = 7;

    public static ReviewNoteInput Make(DayReview day, string timeline, ReviewData data, List<Instruction> active)
    {
        var earliest = day.Day.AddDays(-RecentCount);

        var recent = data.Days
            .Where(item => item.Day < day.Day && item.Day >= earliest)
            .OrderByDescending(item => item.Day)
            .Select(item => new RecentDay(item.Day, item.Score, item.AiNote))
            .ToList();

        var running = active
            .Select(instruction => new ActiveInstruction(instruction.Id, instruction.Summary ?? instruction.Text))
            .ToList();

        return new ReviewNoteInput(day, timeline, recent, data.Weeks, running);
    }
}

public sealed record RecentDay(DateOnly Day, string Score, string? Note);

public sealed record ActiveInstruction(string Id, string Summary);
