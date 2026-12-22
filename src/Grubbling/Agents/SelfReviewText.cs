namespace Grubbling.Agents;

// The runs a weekly look back reads, as lines for its prompt: when, what started it, how it ended, the tools it used,
// and what it said. Each summary is cut, so twenty runs stay short. Pure.
public static class SelfReviewText
{
    const int SummaryLimit = 400;

    public static string Runs(IReadOnlyList<AgentRun> runs, TimeZoneInfo zone)
    {
        if (runs.Count == 0)
        {
            return "Your runs since the last look back: none.";
        }

        var lines = runs.Select(run => RunLine(run, zone));
        return $"Your runs since the last look back ({runs.Count}, newest first):\n" + string.Join("\n", lines);
    }

    static string RunLine(AgentRun run, TimeZoneInfo zone)
    {
        var line = $"- [{AgentFormat.Local(run.StartedUtc, zone)}] {run.Trigger}: {run.Status}, {ToolWords(run.Steps)}.";

        if (!string.IsNullOrWhiteSpace(run.Problem))
        {
            line += $" Problem: {run.Problem}";
        }

        var summary = string.IsNullOrWhiteSpace(run.Summary) ? "(no summary)" : AgentFormat.Cut(run.Summary, SummaryLimit);
        return $"{line}\n  Said: {summary}";
    }

    // Each tool once, with how often it was called, such as "get_states x3, get_history".
    static string ToolWords(List<AgentStep> steps)
    {
        if (steps.Count == 0)
        {
            return "no tools";
        }

        var counts = steps
            .GroupBy(step => step.Tool)
            .Select(group => group.Count() == 1 ? group.Key : $"{group.Key} x{group.Count()}");

        return "tools: " + string.Join(", ", counts);
    }
}
