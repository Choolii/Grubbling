namespace Grubbling.Reviews;

// One week (Monday to Sunday) folded into a few totals, once all its days are older than two weeks (see ReviewCompaction).
public sealed record WeekSummary
{
    public DateOnly WeekStart { get; init; }

    public int GoalsMet { get; init; }

    public int GoalsTotal { get; init; }

    public int RulesFollowed { get; init; }

    public int RulesTotal { get; init; }

    public int ManualChanges { get; init; }

    public decimal? Saved { get; init; }

    // The currency the saving is in, such as SEK. Null when no goal of the week had a saving.
    public string? SavedUnit { get; init; }

    public List<ReviewProblem> TopProblems { get; init; } = [];

    // The AI notes of the week, joined with " | " and cut to 300 characters.
    public string Notes { get; init; } = string.Empty;
}
