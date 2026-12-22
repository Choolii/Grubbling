using Grubbling.Settings;
using Grubbling.Storage;

namespace Grubbling.Agents;

// Keeps the runs of every agent in agent-runs.json. Each agent keeps its newest runs only, so the file stays small.
public sealed class AgentRunStore(GrubblingSettings settings)
{
    // The runs kept for each agent. The oldest go when a newer run is saved.
    public const int KeptPerAgent = 30;

    // The runs of each agent that keep their prompt and the model's words. A prompt can be 20000 characters, so the
    // older runs drop them, and keep their steps and summary.
    public const int PromptsKeptPerAgent = 5;

    const string FileName = "agent-runs.json";

    readonly JsonFile<List<AgentRun>> file = new(Path.Combine(settings.DataDirectory, FileName));

    // Adds the run, then drops the oldest runs of that agent past the limit.
    public Task SaveAsync(AgentRun run, CancellationToken ct = default)
    {
        return file.ChangeAsync(runs =>
        {
            runs.Add(run);
            KeepNewest(runs, run.AgentId, run.StartedUtc);
            DropOldPrompts(runs, run.AgentId);
        }, ct);
    }

    // Newest first.
    public async Task<List<AgentRun>> ListAsync(string agentId, CancellationToken ct = default)
    {
        var runs = await file.LoadAsync(ct);
        return runs
            .Where(run => run.AgentId == agentId)
            .OrderByDescending(run => run.StartedUtc)
            .ToList();
    }

    // Null when the agent has no run with this id.
    public async Task<AgentRun?> GetAsync(string agentId, string runId, CancellationToken ct = default)
    {
        var runs = await file.LoadAsync(ct);
        return runs.FirstOrDefault(run => run.AgentId == agentId && run.Id == runId);
    }

    // The runs of every agent, for the timeline.
    public Task<List<AgentRun>> AllAsync(CancellationToken ct = default)
    {
        return file.LoadAsync(ct);
    }

    public Task DeleteForAgentAsync(string agentId, CancellationToken ct = default)
    {
        return file.ChangeAsync(runs =>
        {
            runs.RemoveAll(run => run.AgentId == agentId);
        }, ct);
    }

    // Keeps the newest runs of one agent, and also every scheduled run of the last day. The scheduler counts those to
    // hold the agent to its runs per day, and MaxRunsPerDay can be more than KeptPerAgent. The newest look back is kept
    // too, since the profile shows it and the next one is due a week after it. Other agents' runs are not touched.
    static void KeepNewest(List<AgentRun> runs, string agentId, DateTimeOffset newestStart)
    {
        var agentRuns = runs.Where(run => run.AgentId == agentId).ToList();
        var keep = agentRuns
            .OrderByDescending(run => run.StartedUtc)
            .Take(KeptPerAgent)
            .Select(run => run.Id)
            .ToHashSet();

        var lastReview = SelfReview.LastReview(agentRuns);
        if (lastReview is not null)
        {
            keep.Add(lastReview.Id);
        }

        runs.RemoveAll(run => run.AgentId == agentId && !keep.Contains(run.Id) && (run.TestRun || newestStart - run.StartedUtc > TimeSpan.FromDays(1)));
    }

    static void DropOldPrompts(List<AgentRun> runs, string agentId)
    {
        var withPrompt = runs
            .Where(run => run.AgentId == agentId)
            .OrderByDescending(run => run.StartedUtc)
            .Take(PromptsKeptPerAgent)
            .Select(run => run.Id)
            .ToHashSet();

        for (var index = 0; index < runs.Count; index++)
        {
            var run = runs[index];
            if (run.AgentId != agentId || withPrompt.Contains(run.Id) || run.Prompt is null)
            {
                continue;
            }

            runs[index] = run with { Prompt = null, Replies = [] };
        }
    }
}
