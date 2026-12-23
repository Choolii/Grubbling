using System.ComponentModel;
using System.Reflection;
using ModelContextProtocol.Server;
using Grubbling.Agents;

namespace Grubbling.Mcp;

// The MCP tools the chat with Grubbling can use. The ones that read are looked up when they are needed (see SearchToolsTool).
// Of the ones that change something, only those in ChatChanges are here, and calling one only asks the user.
public sealed class McpChatTools(IServiceProvider services)
{
    // Read tools the chat goes without. Reading an agent's messages marks them as read, so the user would miss them.
    // Writing a cron expression asks the AI once more, and only helps when an agent is set up.
    static readonly HashSet<string> LeftOut = ["get_agent_messages", "suggest_agent_cron"];

    static readonly List<ToolMethod> Methods = FindMethods((tool, name) => tool.ReadOnly && !LeftOut.Contains(name) && !MainAgent.Build().Tools.Contains(name));

    static readonly List<ToolMethod> Changes = FindMethods((tool, name) => !tool.ReadOnly && ChatChanges.Has(name));

    // The tools that read, with their descriptions, for a search.
    public static IReadOnlyList<ToolMethod> All => Methods;

    // Null when the chat has no MCP tool with this name.
    public IAgentTool? Find(string name)
    {
        if (Changes.FirstOrDefault(tool => tool.Name == name) is { } change)
        {
            return ActivatorUtilities.CreateInstance<ChatChangeTool>(services, Build(change));
        }

        return Methods.FirstOrDefault(tool => tool.Name == name) is { } found ? Build(found) : null;
    }

    // The tool that makes a change for real, once. Only for a change the user has approved (see ChatChangeRunner).
    public McpChatTool? ForApprovedChange(string name, McpChanges approved)
    {
        return Changes.FirstOrDefault(tool => tool.Name == name) is { } change ? Build(change, approved) : null;
    }

    McpChatTool Build(ToolMethod tool, McpChanges? approved = null)
    {
        return new McpChatTool(tool.Name, tool.Description, tool.Method, services, approved);
    }

    // The tools of the MCP classes that pass the check, by name. A read tool that Grubbling has already is left out.
    static List<ToolMethod> FindMethods(Func<McpServerToolAttribute, string, bool> belongs)
    {
        var tools = new List<ToolMethod>();

        var classes = typeof(McpChatTools).Assembly.GetTypes()
            .Where(type => type.GetCustomAttribute<McpServerToolTypeAttribute>() is not null);

        foreach (var method in classes.SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Static)))
        {
            var tool = method.GetCustomAttribute<McpServerToolAttribute>();
            if (tool is not { Name: { } name } || !belongs(tool, name))
            {
                continue;
            }

            var description = method.GetCustomAttribute<DescriptionAttribute>()?.Description ?? name;
            tools.Add(new ToolMethod(name, description, method));
        }

        return tools.OrderBy(tool => tool.Name, StringComparer.Ordinal).ToList();
    }

    public sealed record ToolMethod(string Name, string Description, MethodInfo Method);
}
