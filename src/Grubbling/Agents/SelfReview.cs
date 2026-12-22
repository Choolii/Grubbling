namespace Grubbling.Agents;

// The weekly look back: once a week an agent reads its own recent runs, judges how well they served its mission, and
// tidies its notes. It is a run like any other, with its own trigger, so it shows in the runs list and its summary is the
// review. It does not count against the agent's runs for the day. Pure, apart from the copy of the agent.
public static class SelfReview
{
    public const string Trigger = "Weekly look back";

    // The local hour the scheduler looks for a review. At night, so it does not wait behind the morning's runs.
    public const int Hour = 3;

    public static readonly TimeSpan Every = TimeSpan.FromDays(7);

    // An agent that has hardly run has nothing to learn from yet.
    public const int MinRuns = 3;

    // The most runs a review reads, newest first, so the prompt stays short.
    public const int MaxRuns = 20;

    public static bool IsReview(string trigger)
    {
        return trigger == Trigger;
    }

    // A copy that can only look back and write notes: no tools of its own and no rights, so only the tools every agent
    // has are left (remember and ask_user). The copy is never saved.
    public static Agent ForReview(Agent agent)
    {
        var copy = agent.WithAskFirst();
        copy.Tools = [];
        copy.Actions = [];
        copy.Instructions = [];
        return copy;
    }

    // Due when the last review is a week old, or there was none, and the agent has run enough since. runs are the
    // agent's runs in any order.
    public static bool IsDue(IReadOnlyList<AgentRun> runs, DateTimeOffset nowUtc)
    {
        var last = LastReview(runs);
        if (last is not null && nowUtc - last.StartedUtc < Every)
        {
            return false;
        }

        return RunsToReview(runs).Count >= MinRuns;
    }

    // The newest review that ended with a summary, or null when there is none. A failed review does not count, so the
    // agent tries again the next night.
    public static AgentRun? LastReview(IReadOnlyList<AgentRun> runs)
    {
        return runs
            .Where(run => IsReview(run.Trigger) && run.Status != AgentRunStatus.Failed)
            .MaxBy(run => run.StartedUtc);
    }

    // The runs since the last review, newest first: not the test runs and not the reviews themselves, failed or not.
    public static List<AgentRun> RunsToReview(IReadOnlyList<AgentRun> runs)
    {
        var since = LastReview(runs)?.StartedUtc ?? DateTimeOffset.MinValue;

        return runs
            .Where(run => !run.TestRun && !IsReview(run.Trigger) && run.StartedUtc > since)
            .OrderByDescending(run => run.StartedUtc)
            .Take(MaxRuns)
            .ToList();
    }
}
