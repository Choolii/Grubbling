using Grubbling.Agents;

namespace Grubbling.Web;

// An agent as the page reads it: the agent itself, and what its newest run said. The summary is only its first line.
// NextRunUtc is when the agent runs next by itself. It is null when the agent only runs when asked, or when the home's zone is not known yet.
public sealed record AgentView(
    Agent Agent,
    DateTimeOffset? LastRunUtc,
    string? LastRunStatus,
    string? LastRunSummary,
    DateTimeOffset? NextRunUtc)
{
    public static async Task<AgentView> Of(Agent agent, AgentRunStore runs, TimeZoneInfo? zone, DateTimeOffset nowUtc, CancellationToken ct)
    {
        var newest = (await runs.ListAsync(agent.Id, ct)).FirstOrDefault();
        var next = zone is null ? null : AgentNextRun.Of(agent, nowUtc, zone);

        return new AgentView(
            agent,
            newest?.StartedUtc,
            newest?.Status,
            FirstLine(newest?.Summary),
            next);
    }

    // The first line that has text. Null when the summary is empty.
    static string? FirstLine(string? summary)
    {
        return summary?
            .Split('\n')
            .Select(line => line.Trim())
            .FirstOrDefault(line => line.Length > 0);
    }
}
