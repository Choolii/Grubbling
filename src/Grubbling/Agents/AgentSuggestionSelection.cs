namespace Grubbling.Agents;

// Which of an agent's suggestions the chat shows and the agent is told about: the ones waiting for the user, and the ones the
// user decided in the last 7 days. A test run's suggestions are left out, because they are not the agent's real work.
public static class AgentSuggestionSelection
{
    // A decided suggestion is shown this many days after the decision, so the agent does not suggest it again too soon.
    public const int DecidedDays = 7;

    // The suggestions to show for one agent, oldest first.
    public static List<AgentSuggestion> For(IEnumerable<AgentSuggestion> all, string agentId, DateTimeOffset nowUtc)
    {
        var cutoff = nowUtc.AddDays(-DecidedDays);

        return all
            .Where(item => item.AgentId == agentId && !item.TestRun)
            .Where(item => IsShown(item, cutoff))
            .OrderBy(item => item.CreatedUtc)
            .ToList();
    }

    static bool IsShown(AgentSuggestion item, DateTimeOffset cutoff)
    {
        if (item.Status == AgentSuggestionStatus.Open)
        {
            return true;
        }

        return DecidedTime(item) >= cutoff;
    }

    // A suggestion answered before DecidedUtc was kept has none, so the time it was made stands in for it.
    static DateTimeOffset DecidedTime(AgentSuggestion item)
    {
        return item.DecidedUtc ?? item.CreatedUtc;
    }
}
