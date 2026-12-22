namespace Grubbling.Agents;

// What Grubbling publishes about itself (see GrubblingEventKinds). The code that knows a thing calls Publish. The watcher reads
// the list once a minute, so a publish never waits for an agent's run. A singleton: the list is shared by every publisher.
public sealed class AgentEvents
{
    // The newest publishes are kept. The minute pass reads them every minute, so the limit is only reached when it stops.
    const int Kept = 100;

    readonly List<PublishedEvent> pending = [];

    readonly object gate = new();

    // Never throws, and never waits for an agent. The text may be empty when the kind says all there is.
    public void Publish(string kind, string text, string? agentId = null)
    {
        lock (gate)
        {
            pending.Add(new PublishedEvent(kind, text, agentId));
            if (pending.Count > Kept)
            {
                pending.RemoveAt(0);
            }
        }
    }

    // The publishes since the last call, oldest first. They are forgotten here, so each one starts an agent once.
    public List<PublishedEvent> Take()
    {
        lock (gate)
        {
            var taken = pending.ToList();
            pending.Clear();
            return taken;
        }
    }
}

// One publish: the Grubbling kind, and the sentence that says what happened, such as "Luftvärmepumpen: Ended early: ...".
// The agent is set only for an agent_done publish: the agent whose run finished.
public sealed record PublishedEvent(string Kind, string Text, string? AgentId = null);
