using System.Collections.Concurrent;

namespace Grubbling.Agents;

// The chat runs that wait or go right now, one for each agent at most. Singleton: the run writes to it and the page reads it.
// A run is opened when it is queued, so the user can stop it before it has started.
public sealed class LiveRuns
{
    readonly ConcurrentDictionary<string, LiveRun> open = new();

    // The agent's live run. The one that was opened when the run was queued, or a new one.
    public LiveRun Open(string agentId)
    {
        return open.GetOrAdd(agentId, _ => new LiveRun());
    }

    // Null when the agent has no chat run now.
    public LiveRun? Find(string agentId)
    {
        return open.GetValueOrDefault(agentId);
    }

    public void Close(string agentId)
    {
        open.TryRemove(agentId, out _);
    }
}
