namespace Grubbling.Agents;

// One thing that starts an agent, besides its schedule. Only the fields of its kind are set (see AgentEventRules).
public sealed class AgentEvent
{
    // State, automation or grubbling (see AgentEventKinds).
    public string Kind { get; set; } = string.Empty;

    // The device of a state event, or the automation of an automation event, by its entity id.
    public string? EntityId { get; set; }

    // A state text such as "heat" or "on". Null means any change of state.
    public string? To { get; set; }

    public decimal? Above { get; set; }

    public decimal? Below { get; set; }

    // How many minutes the state must hold before the agent starts. Only a state event with a condition can have it.
    public int? ForMinutes { get; set; }

    // The Grubbling kind of a grubbling event, such as "new_prices" (see GrubblingEventKinds).
    public string? Event { get; set; }

    // The agent whose finished run starts this one. Only an agent_done event has it (see AgentEventRules).
    public string? AgentId { get; set; }

    // Says which event this is, whatever place it has in the agent's list. The waits and the flutter guard are kept by it,
    // so editing the list never leaves a wait pointing at another event.
    public string KeyText()
    {
        return $"{Kind}|{EntityId}|{To}|{Above}|{Below}|{ForMinutes}|{Event}|{AgentId}";
    }
}
