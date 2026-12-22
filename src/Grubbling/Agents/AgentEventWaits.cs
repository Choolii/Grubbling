namespace Grubbling.Agents;

// The state events that wait for a number of minutes. A wait starts its agent once its state has held for those minutes.
// It is kept in memory, so a wait is lost on a restart: a door that was open across a restart is not reported.
// A wait is found by the agent and the event's key (see AgentEvent.KeyText), not by its place in the list, so editing an
// agent never makes a wait point at another event.
public sealed class AgentEventWaits
{
    readonly Dictionary<(string AgentId, string Key), Wait> waiting = [];

    // Starts a wait, or restarts it. The trigger is the sentence the run reads when the wait is over.
    public void Start(string agentId, AgentEvent ev, DateTimeOffset sinceUtc, int minutes, string trigger)
    {
        var key = ev.KeyText();
        waiting[(agentId, key)] = new Wait(agentId, key, trigger, sinceUtc.AddMinutes(minutes));
    }

    // Forgets a wait, because its state stopped holding.
    public void Forget(string agentId, AgentEvent ev)
    {
        waiting.Remove((agentId, ev.KeyText()));
    }

    // The waits that have held long enough. They are forgotten here, so each one starts its agent once.
    public List<Wait> TakeDue(DateTimeOffset nowUtc)
    {
        var due = waiting.Values.Where(wait => wait.DueUtc <= nowUtc).ToList();
        foreach (var wait in due)
        {
            waiting.Remove((wait.AgentId, wait.Key));
        }

        return due;
    }

    public sealed record Wait(string AgentId, string Key, string Trigger, DateTimeOffset DueUtc);
}
