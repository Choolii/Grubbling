namespace Grubbling.Reviews;

// Warnings and failures, merged by their text, so a problem that came again reads as one line with a count. Pure.
public static class ReviewProblems
{
    // A day shows at most this many lines. The most frequent come first.
    public const int MaxLines = 10;

    // A week shows its most frequent problems only.
    public const int WeekLines = 3;

    public static List<ReviewProblem> Merge(IEnumerable<string> messages)
    {
        return Top(messages.Select(message => new ReviewProblem(message, 1)), MaxLines);
    }

    // The same text adds up, and the most frequent come first. Ties keep the alphabetical order, so the result is the same every time.
    public static List<ReviewProblem> Top(IEnumerable<ReviewProblem> problems, int limit)
    {
        return problems
            .GroupBy(problem => problem.Text)
            .Select(group => new ReviewProblem(group.Key, group.Sum(problem => problem.Count)))
            .OrderByDescending(problem => problem.Count)
            .ThenBy(problem => problem.Text, StringComparer.Ordinal)
            .Take(limit)
            .ToList();
    }
}
