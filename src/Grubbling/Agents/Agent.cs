namespace Grubbling.Agents;

// One agent the user set up: a mission in plain text, its own model, when it runs, what it may see and the tools it may use.
// Stored in agents.json.
public sealed class Agent
{
    // Short, like an instruction id, so it is easy to read and to name in a URL.
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];

    public string Name { get; set; } = string.Empty;

    // The user's words. The AI reads them as its instruction.
    public string Mission { get; set; } = string.Empty;

    // The AI model that runs the agent. Null means the drafting model, the same one the instructions use.
    public string? ModelId { get; set; }

    // When the agent runs, by local time. Empty means it only runs when asked.
    public List<AgentSchedule> Schedule { get; set; } = [];

    // One standard five-field cron expression, for times the rows cannot say, such as every 15 minutes (see Cron/CronRules).
    // Null when the agent has none. Its times are local, in the home's zone.
    public string? Cron { get; set; }

    // Other things that start the agent: a device changes, an automation runs, or Grubbling knows something (see AgentEvent).
    public List<AgentEvent> Events { get; set; } = [];

    // What the read tools may see. Nothing outside it is answered.
    public AgentScope Scope { get; set; } = new();

    // The names of the tools the agent may use (see AgentToolbox). A tool that is not listed is refused.
    public List<string> Tools { get; set; } = [];

    // The Home Assistant notify services the agent's notifications go to, such as notify.mobile_app_pixel (see NotifyTargets).
    public List<string> NotifyTargets { get; set; } = [];

    // The devices the agent may act on, and the services it may call on each (see AgentActionRight). Empty means no device.
    public List<AgentActionRight> Actions { get; set; } = [];

    // How the agent acts on those devices: AgentActModes.AskFirst, or AgentActModes.ActDirectly.
    public string ActMode { get; set; } = AgentActModes.AskFirst;

    // The instructions the agent may pause and resume. An instruction that is not listed is refused.
    public List<string> Instructions { get; set; } = [];

    public string Status { get; set; } = AgentStatus.Active;

    // How many scheduled runs a day may start. A run that is asked for by hand is not counted.
    public int MaxRunsPerDay { get; set; } = 24;

    // How many tool calls one run may make before it has to write its summary.
    public int MaxToolCalls { get; set; } = 15;

    public DateTimeOffset CreatedUtc { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset UpdatedUtc { get; set; }

    // A copy for a chat run: the same agent, but it asks before it acts on a device, whatever its own mode is.
    // The copy is never saved. The lists are shared, since a run only reads them.
    public Agent WithAskFirst()
    {
        var copy = (Agent)MemberwiseClone();
        copy.ActMode = AgentActModes.AskFirst;
        return copy;
    }
}
