using System.Text.Json;
using Grubbling.Mcp;

namespace Grubbling.Agents;

// Looks up more tools for the chat with Grubbling. The model starts with the common tools only, since a long list costs
// tokens and makes a small model choose badly. What is found here is added to its tools from the next turn.
// Only the main agent has it (see AgentToolbox.MainOnly).
public sealed class SearchToolsTool : IAgentTool
{
    public const string ToolName = "search_tools";

    public string Name => ToolName;

    public string Description =>
        "Find more tools that read the home, when yours do not have the answer: costs and savings, goal checks, rule runs, manual overrides, the log, "
        + "the automation behind a rule, what needs attention, runs of agents, handbooks, devices and rooms, settings status.";

    public string Level => AgentToolLevels.Read;

    public JsonElement Parameters { get; } = AgentSchema.Parse("""
        {
          "type": "object",
          "properties": {
            "query": { "type": "string", "description": "What you want to know, as a few English words, such as 'manual overrides'" }
          },
          "required": ["query"]
        }
        """);

    public Task<string> RunAsync(JsonElement arguments, AgentToolContext context, CancellationToken ct)
    {
        return Task.FromResult(Search(arguments, context));
    }

    static string Search(JsonElement arguments, AgentToolContext context)
    {
        if (!MainAgent.Is(context.Agent.Id))
        {
            return AgentAnswer.Error("Only Grubbling may look up more tools.");
        }

        var query = AgentArguments.Text(arguments, "query");
        if (string.IsNullOrWhiteSpace(query))
        {
            return AgentAnswer.Error("query is needed: a few words about what you want to know.");
        }

        var found = ToolSearch.Find(query, McpChatTools.All.Select(tool => (tool.Name, tool.Description)));
        if (found.Count == 0)
        {
            // The names alone are often enough for the model to search again with better words.
            return AgentAnswer.Json(new
            {
                found = Array.Empty<string>(),
                note = "Nothing matched. Search again with words from one of these names.",
                names = McpChatTools.All.Select(tool => tool.Name)
            });
        }

        context.LoadedTools.UnionWith(found);
        return AgentAnswer.Json(new
        {
            note = "You can call these now.",
            found = found.Select(name => McpChatTools.All.First(tool => tool.Name == name)).Select(tool => new { tool.Name, tool.Description })
        });
    }
}
