using Grubbling.Executor;
using Grubbling.Reviews;

namespace Grubbling.Agents;

// How many actions an agent may make: at most MaxPerRun in one run, and at most MaxPerDay in one local day. The day is counted
// from the log, so a restart does not start it again. Only what was carried out counts: a call that ran or failed. A request the
// user approved runs through ServiceRunner and logs ran, so it counts too, and a request still waiting does not.
public sealed class AgentActLimits(ActionLog log, TimeProvider timeProvider)
{
    public const int MaxPerRun = 3;

    public const int MaxPerDay = 10;

    // Null when the run may act once more. Otherwise the sentence the AI reads, which says why it may not.
    public async Task<string?> ProblemAsync(AgentToolContext context, CancellationToken ct)
    {
        if (context.ActionsThisRun >= MaxPerRun)
        {
            return $"This run has used its {MaxPerRun} actions. Write your summary now.";
        }

        var today = ReviewClock.LocalDay(timeProvider.GetUtcNow(), context.Zone);
        var entries = await log.ListAsync(ActionLog.MaxEntries, ct);
        var made = entries.Count(entry =>
            entry.AgentId == context.Agent.Id
            && (entry.Kind == LogKinds.Ran || entry.Kind == LogKinds.Failed)
            && ReviewClock.LocalDay(entry.TimeUtc, context.Zone) == today);

        if (made >= MaxPerDay)
        {
            return $"The agent has made {MaxPerDay} actions today. Write a note instead.";
        }

        return null;
    }
}
