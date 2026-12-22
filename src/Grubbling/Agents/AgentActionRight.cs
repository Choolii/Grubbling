namespace Grubbling.Agents;

// One device an agent may act on, and the services it may call on that device, such as turn_on. Stored inside agents.json.
// The services must be in AgentActionTable, which is checked when the agent is saved and again on every call.
public sealed class AgentActionRight
{
    public string EntityId { get; set; } = string.Empty;

    public List<string> Services { get; set; } = [];
}

// How an agent acts on the devices it has a right to. Ask first is the default. Act directly still asks first on every
// device where the user did not allow it, so the mode never goes around the device right (see AgentActionRules).
public static class AgentActModes
{
    public const string AskFirst = "ask_first";

    public const string ActDirectly = "act_directly";
}
