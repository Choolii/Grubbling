using System.ComponentModel;
using System.Reflection;
using ModelContextProtocol.Server;
using Grubbling.Agents;

namespace Grubbling.Mcp;

// The MCP tools the chat with Grubbling can look up and use (see SearchToolsTool). Only the ones that read: a tool that
// changes something needs the user's approval, and the chat has none to ask for here.
public sealed class McpChatTools(IServiceProvider services)
{
    // Read tools the chat goes without. Reading an agent's messages marks them as read, so the user would miss them.
    // Writing a cron expression asks the AI once more, and only helps when an agent is set up.
    static readonly HashSet<string> LeftOut = ["get_agent_messages", "suggest_agent_cron"];

    static readonly List<ToolMethod> Methods = FindMethods();

    // The tools with their descriptions, for a search.
    public static IReadOnlyList<ToolMethod> All => Methods;

    // Null when the chat has no MCP tool with this name.
    public McpChatTool? Find(string name)
    {
        var found = Methods.FirstOrDefault(tool => tool.Name == name);
        return found is null ? null : new McpChatTool(found.Name, found.Description, found.Method, services);
    }

    // Every read tool of the MCP classes. One that Grubbling has already, by the same name, is left out.
    static List<ToolMethod> FindMethods()
    {
        var own = MainAgent.Build().Tools;
        var tools = new List<ToolMethod>();

        var classes = typeof(McpChatTools).Assembly.GetTypes()
            .Where(type => type.GetCustomAttribute<McpServerToolTypeAttribute>() is not null);

        foreach (var method in classes.SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Static)))
        {
            var tool = method.GetCustomAttribute<McpServerToolAttribute>();
            if (tool is not { ReadOnly: true, Name: { } name } || LeftOut.Contains(name) || own.Contains(name))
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
