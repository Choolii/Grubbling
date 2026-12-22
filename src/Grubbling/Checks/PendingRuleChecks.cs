namespace Grubbling.Checks;

// The runs waiting for their follow-through check, about 30 seconds after they ran. Kept in memory and read by the
// executor tick. A run that is still waiting when Grubbling stops keeps "not checked", which is an honest answer.
public sealed class PendingRuleChecks
{
    readonly object gate = new();
    readonly List<Pending> waiting = [];

    public void Add(RuleRun run, DateTimeOffset dueUtc)
    {
        lock (gate)
        {
            waiting.Add(new Pending(run, dueUtc));
        }
    }

    // Removes and returns the runs whose check is due. The others keep waiting.
    public List<RuleRun> TakeDue(DateTimeOffset nowUtc)
    {
        lock (gate)
        {
            var due = waiting
                .Where(item => item.DueUtc <= nowUtc)
                .Select(item => item.Run)
                .ToList();

            waiting.RemoveAll(item => item.DueUtc <= nowUtc);
            return due;
        }
    }

    sealed record Pending(RuleRun Run, DateTimeOffset DueUtc);
}
