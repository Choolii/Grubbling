using Grubbling.Llm;
using Grubbling.Mcp;

namespace Grubbling.Agents;

// Every tool the agents may use, registered once. It finds a tool by its name, and says which tools an agent may send to the model.
// Grubbling itself can also look up the MCP tools that read, and ask for the changes in ChatChanges. They are not in All, so
// no other agent is offered them.
public sealed class AgentToolbox(IEnumerable<IAgentTool> tools, McpChatTools more)
{
    // The tools every agent has, whether or not it lists them: its own memory and its questions to the user.
    // They are not offered on the Agents page, since no agent is without them.
    public static readonly IReadOnlySet<string> AlwaysOn = new HashSet<string>(StringComparer.Ordinal)
    {
        RememberTool.ToolName,
        AskUserTool.ToolName
    };

    // The tools only Grubbling itself has, so the other agents can never ask each other or Grubbling. They are not offered
    // on the Agents page, and the rules refuse them for a saved agent.
    public static readonly IReadOnlySet<string> MainOnly = new HashSet<string>(StringComparer.Ordinal)
    {
        GetAgentsTool.ToolName,
        AskAgentTool.ToolName,
        SearchToolsTool.ToolName
    };

    readonly List<IAgentTool> all = tools.ToList();

    public IReadOnlyList<IAgentTool> All => all;

    public IReadOnlySet<string> Names => all.Select(tool => tool.Name).ToHashSet(StringComparer.Ordinal);

    // Null when no tool has the name. A tool that is called by a name that is not here is refused.
    public IAgentTool? Find(string name)
    {
        return all.FirstOrDefault(tool => tool.Name == name);
    }

    // The tool when this agent may call it, or null.
    public IAgentTool? FindFor(Agent agent, string name)
    {
        if (Allows(agent, name))
        {
            return Find(name);
        }

        return MainAgent.Is(agent.Id) ? more.Find(name) : null;
    }

    public static bool IsAlwaysOn(string name)
    {
        return AlwaysOn.Contains(name);
    }

    // Whether the agent may call the tool: it is always on, or the agent lists it. A main-only tool needs Grubbling itself.
    public static bool Allows(Agent agent, string name)
    {
        if (MainOnly.Contains(name) && !MainAgent.Is(agent.Id))
        {
            return false;
        }

        return IsAlwaysOn(name) || agent.Tools.Contains(name);
    }

    // The tools the agent may use, as the model sees them. A name that the agent lists but the toolbox lacks is left out.
    // Loaded holds the names of the tools the run has looked up.
    public List<ToolSpec> SpecsFor(Agent agent, IReadOnlySet<string>? loaded = null)
    {
        var own = all.Where(tool => Allows(agent, tool.Name));
        var changes = MainAgent.Is(agent.Id) ? ChatChanges.Names : [];
        var lookedUp = (loaded ?? new HashSet<string>())
            .Union(changes)
            .Where(name => !Allows(agent, name))
            .Order(StringComparer.Ordinal)
            .Select(name => FindFor(agent, name))
            .OfType<IAgentTool>();

        return own
            .Concat(lookedUp)
            .Select(tool => new ToolSpec(tool.Name, tool.Description, tool.Parameters))
            .ToList();
    }
}
