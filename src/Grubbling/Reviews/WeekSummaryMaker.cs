namespace Grubbling.Reviews;

// Folds one week of days into its totals. Pure. Only the totals and the most frequent problems are kept, so a week stays small.
public static class WeekSummaryMaker
{
    public const int MaxNotesLength = 300;

    public static WeekSummary Make(DateOnly weekStart, List<DayReview> days)
    {
        var goals = days.SelectMany(day => day.Goals).ToList();
        var rules = days.SelectMany(day => day.Rules).ToList();
        var problems = days.SelectMany(day => day.Problems);

        return new WeekSummary
        {
            WeekStart = weekStart,
            GoalsMet = goals.Count(goal => goal.Met),
            GoalsTotal = goals.Count,
            RulesFollowed = rules.Count(rule => !ReviewScore.WasMissed(rule)),
            RulesTotal = rules.Count,
            ManualChanges = days.Sum(day => day.ManualChanges.Values.Sum()),
            Saved = ReviewScore.SavedTotal(goals),
            SavedUnit = ReviewScore.SavedUnit(goals),
            TopProblems = ReviewProblems.Top(problems, ReviewProblems.WeekLines),
            Notes = NotesOf(days)
        };
    }

    // The notes are read oldest first, joined, and cut to the limit. Cutting keeps the start of the week.
    static string NotesOf(List<DayReview> days)
    {
        var notes = days
            .Where(day => day.AiNote is not null)
            .OrderBy(day => day.Day)
            .Select(day => day.AiNote!);

        var text = string.Join(" | ", notes);
        return text.Length <= MaxNotesLength ? text : text[..MaxNotesLength];
    }
}
