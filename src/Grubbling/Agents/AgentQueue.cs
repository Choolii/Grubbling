using System.Threading.Channels;

namespace Grubbling.Agents;

// The runs waiting for the worker, and the agents that are waiting or running. An agent has at most one run at a time:
// a second request for it is refused until the first has ended. The chat runs wait in a line of their own, so a message is
// not held up by a scheduled run. Singleton: the queue and the set are shared by the app.
public sealed class AgentQueue
{
    readonly Channel<AgentQueueItem> waiting = Channel.CreateUnbounded<AgentQueueItem>();

    readonly Channel<AgentQueueItem> waitingChats = Channel.CreateUnbounded<AgentQueueItem>();

    readonly HashSet<string> busy = [];

    readonly object gate = new();

    // True when the agent was free, and it is now reserved. The caller must Release it when the run ends.
    public bool TryReserve(string agentId)
    {
        lock (gate)
        {
            return busy.Add(agentId);
        }
    }

    public void Release(string agentId)
    {
        lock (gate)
        {
            busy.Remove(agentId);
        }
    }

    public bool IsBusy(string agentId)
    {
        lock (gate)
        {
            return busy.Contains(agentId);
        }
    }

    public void Enqueue(AgentQueueItem item)
    {
        var line = AgentChatRuns.IsChat(item.Trigger) ? waitingChats : waiting;
        line.Writer.TryWrite(item);
    }

    // The number of runs that wait for the worker, chat runs too. Tests read it to see what was queued.
    public int Waiting => waiting.Reader.Count + waitingChats.Reader.Count;

    public ValueTask<AgentQueueItem> NextAsync(CancellationToken ct)
    {
        return waiting.Reader.ReadAsync(ct);
    }

    public ValueTask<AgentQueueItem> NextChatAsync(CancellationToken ct)
    {
        return waitingChats.Reader.ReadAsync(ct);
    }
}

// A run that is waiting: which agent, and what started it, such as "Scheduled 07:00".
public sealed record AgentQueueItem(string AgentId, string Trigger);
