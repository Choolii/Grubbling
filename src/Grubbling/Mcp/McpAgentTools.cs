using System.ComponentModel;
using ModelContextProtocol.Server;
using Grubbling.Web;

namespace Grubbling.Mcp;

// The Agents page as MCP tools. Each tool calls the page's own API (see McpApi), so it reads and checks exactly what the
// page does. A tool that changes something runs through McpChanges: only a client with the right may, and it is written on
// the timeline. The answer is the page's JSON as it is.
// Approving and rejecting a device action are left out on purpose. They are a person saying yes to an agent acting on a
// device, so an MCP client must not give that answer. The waiting actions can be read, and the user answers them on the page.
// Creating and changing an agent, and the AI jobs, are in McpAgentFormTools.
[McpServerToolType]
public sealed class McpAgentTools
{
    [McpServerTool(Name = "get_agent", ReadOnly = true)]
    [Description("Returns one agent with everything the Agents page shows: mission, schedule, events, scope, tools, device rights, status, limits and its last run.")]
    public static Task<string> GetAgentAsync(
        McpApi api,
        [Description("The agent id, from list_agents.")] string id,
        CancellationToken cancellationToken)
    {
        return api.GetAsync(AgentPath(id), cancellationToken);
    }

    [McpServerTool(Name = "get_agent_runs", ReadOnly = true)]
    [Description("Returns the runs of an agent, newest first, without their steps. Use get_agent_run for the steps of one run.")]
    public static Task<string> GetAgentRunsAsync(
        McpApi api,
        [Description("The agent id, from list_agents.")] string id,
        CancellationToken cancellationToken)
    {
        return api.GetAsync($"{AgentPath(id)}/runs", cancellationToken);
    }

    [McpServerTool(Name = "get_agent_run", ReadOnly = true)]
    [Description("Returns one run of an agent with its steps, what it read, asked and did.")]
    public static Task<string> GetAgentRunAsync(
        McpApi api,
        [Description("The agent id, from list_agents.")] string id,
        [Description("The run id, from get_agent_runs.")] string run_id,
        CancellationToken cancellationToken)
    {
        return api.GetAsync($"{AgentPath(id)}/runs/{Uri.EscapeDataString(run_id)}", cancellationToken);
    }

    [McpServerTool(Name = "list_agent_tools", ReadOnly = true)]
    [Description("Returns the tools an agent may be given, each with a line about it and its level, read or note.")]
    public static Task<string> ListAgentToolsAsync(McpApi api, CancellationToken cancellationToken)
    {
        return api.GetAsync("api/agents/tools", cancellationToken);
    }

    [McpServerTool(Name = "list_built_in_agents", ReadOnly = true)]
    [Description("Returns the AI jobs the Agents page lists with the agents: what each does, its model and its last run.")]
    public static Task<string> ListBuiltInAgentsAsync(McpApi api, CancellationToken cancellationToken)
    {
        return api.GetAsync("api/agents/built-in", cancellationToken);
    }

    [McpServerTool(Name = "list_ready_made_agents", ReadOnly = true)]
    [Description("Returns the ready-made agents the page offers, each with its key. Add one with add_ready_made_agent.")]
    public static Task<string> ListReadyMadeAgentsAsync(McpApi api, CancellationToken cancellationToken)
    {
        return api.GetAsync("api/agents/ready-made", cancellationToken);
    }

    [McpServerTool(Name = "list_agent_suggestions", ReadOnly = true)]
    [Description("Returns the open suggestions the agents made, newest first, each with the agent that made it. Answer one with use_agent_suggestion or dismiss_agent_suggestion.")]
    public static Task<string> ListAgentSuggestionsAsync(McpApi api, CancellationToken cancellationToken)
    {
        return api.GetAsync("api/agents/suggestions", cancellationToken);
    }

    [McpServerTool(Name = "list_waiting_agent_actions", ReadOnly = true)]
    [Description("Returns the device actions agents want to take that wait for the user's answer. Read only: the user approves or rejects them on the Agents page.")]
    public static Task<string> ListWaitingAgentActionsAsync(McpApi api, CancellationToken cancellationToken)
    {
        return api.GetAsync("api/agents/actions", cancellationToken);
    }

    [McpServerTool(Name = "list_agent_areas", ReadOnly = true)]
    [Description("Returns the room names a scope can pick from, as Home Assistant has them.")]
    public static Task<string> ListAgentAreasAsync(McpApi api, CancellationToken cancellationToken)
    {
        return api.GetAsync("api/agents/areas", cancellationToken);
    }

    [McpServerTool(Name = "list_entity_areas", ReadOnly = true)]
    [Description("Returns the room of each device, by Home Assistant's areas, as a map from device id to room.")]
    public static Task<string> ListEntityAreasAsync(McpApi api, CancellationToken cancellationToken)
    {
        return api.GetAsync("api/agents/entity-areas", cancellationToken);
    }

    [McpServerTool(Name = "list_notify_services", ReadOnly = true)]
    [Description("Returns the notify services an agent's notifications can go to, for notify_targets. Home Assistant has to answer.")]
    public static Task<string> ListNotifyServicesAsync(McpApi api, CancellationToken cancellationToken)
    {
        return api.GetAsync("api/agents/notify-services", cancellationToken);
    }

    [McpServerTool(Name = "list_act_services", ReadOnly = true)]
    [Description("Returns the services an agent may call on a device, by domain, as the act rights offer them.")]
    public static Task<string> ListActServicesAsync(McpApi api, CancellationToken cancellationToken)
    {
        return api.GetAsync("api/agents/act-services", cancellationToken);
    }

    [McpServerTool(Name = "preview_agent_cron", ReadOnly = true)]
    [Description("Returns when a cron expression runs next, in the home's time zone. Nothing is saved.")]
    public static Task<string> PreviewAgentCronAsync(
        McpApi api,
        [Description("A five-field cron expression, from suggest_agent_cron or typed by the user.")] string expression,
        CancellationToken cancellationToken)
    {
        return api.GetAsync($"api/agents/cron/preview?expression={Uri.EscapeDataString(expression)}", cancellationToken);
    }

    [McpServerTool(Name = "suggest_agent_cron", ReadOnly = true)]
    [Description("Writes a cron expression from a sentence about when an agent runs, such as every 15 minutes on weekdays. Uses the drafting AI. Nothing is saved.")]
    public static Task<string> SuggestAgentCronAsync(
        McpApi api,
        [Description("The sentence about when the agent runs, in the user's words. At most 500 characters.")] string text,
        CancellationToken cancellationToken)
    {
        return api.PostAsync("api/agents/cron/suggest", new TextRequest(text), cancellationToken);
    }

    [McpServerTool(Name = "delete_agent", ReadOnly = false, Destructive = true)]
    [Description("Deletes an agent and its runs, the same as Delete on the Agents page. It cannot be undone. Needs the client's right to change Grubbling.")]
    public static Task<string> DeleteAgentAsync(
        McpApi api,
        McpChanges changes,
        [Description("The agent id, from list_agents.")] string id,
        CancellationToken cancellationToken)
    {
        return changes.RunAsync(
            $"Deleted agent {id}",
            () => api.DeleteAsync(AgentPath(id), cancellationToken),
            cancellationToken);
    }

    [McpServerTool(Name = "pause_agent", ReadOnly = false)]
    [Description("Pauses an agent, the same as Pause on the Agents page. Needs the client's right to change Grubbling.")]
    public static Task<string> PauseAgentAsync(
        McpApi api,
        McpChanges changes,
        [Description("The agent id, from list_agents.")] string id,
        CancellationToken cancellationToken)
    {
        return changes.RunAsync(
            $"Paused agent {id}",
            () => api.PostAsync($"{AgentPath(id)}/pause", null, cancellationToken),
            cancellationToken);
    }

    [McpServerTool(Name = "resume_agent", ReadOnly = false)]
    [Description("Resumes a paused agent, the same as Resume on the Agents page. Needs the client's right to change Grubbling.")]
    public static Task<string> ResumeAgentAsync(
        McpApi api,
        McpChanges changes,
        [Description("The agent id, from list_agents.")] string id,
        CancellationToken cancellationToken)
    {
        return changes.RunAsync(
            $"Resumed agent {id}",
            () => api.PostAsync($"{AgentPath(id)}/resume", null, cancellationToken),
            cancellationToken);
    }

    [McpServerTool(Name = "run_agent", ReadOnly = false)]
    [Description("Runs an agent now, the same as Run on the Agents page, and waits for its answer. It can take up to two minutes. Needs the client's right to change Grubbling.")]
    public static Task<string> RunAgentAsync(
        McpApi api,
        McpChanges changes,
        [Description("The agent id, from list_agents.")] string id,
        CancellationToken cancellationToken)
    {
        return changes.RunAsync(
            $"Ran agent {id} by hand",
            () => api.PostAsync($"{AgentPath(id)}/run", null, cancellationToken),
            cancellationToken);
    }

    [McpServerTool(Name = "add_ready_made_agent", ReadOnly = false)]
    [Description("Adds a ready-made agent, the same as its button on the Agents page. Its checks run first. Needs the client's right to change Grubbling.")]
    public static Task<string> AddReadyMadeAgentAsync(
        McpApi api,
        McpChanges changes,
        [Description("The key of the ready-made agent, from list_ready_made_agents.")] string key,
        CancellationToken cancellationToken)
    {
        return changes.RunAsync(
            $"Added ready-made agent {key}",
            () => api.PostAsync($"api/agents/ready-made/{Uri.EscapeDataString(key)}", null, cancellationToken),
            cancellationToken);
    }

    [McpServerTool(Name = "use_agent_suggestion", ReadOnly = false)]
    [Description("Uses an open suggestion, the same as Use on the Agents page. A note is saved into the home's memory. Needs the client's right to change Grubbling.")]
    public static Task<string> UseAgentSuggestionAsync(
        McpApi api,
        McpChanges changes,
        [Description("The suggestion id, from list_agent_suggestions.")] string id,
        CancellationToken cancellationToken)
    {
        return changes.RunAsync(
            $"Used agent suggestion {id}",
            () => api.PostAsync($"api/agents/suggestions/{Uri.EscapeDataString(id)}/use", null, cancellationToken),
            cancellationToken);
    }

    [McpServerTool(Name = "dismiss_agent_suggestion", ReadOnly = false)]
    [Description("Dismisses an open suggestion, the same as Dismiss on the Agents page. Needs the client's right to change Grubbling.")]
    public static Task<string> DismissAgentSuggestionAsync(
        McpApi api,
        McpChanges changes,
        [Description("The suggestion id, from list_agent_suggestions.")] string id,
        CancellationToken cancellationToken)
    {
        return changes.RunAsync(
            $"Dismissed agent suggestion {id}",
            () => api.PostAsync($"api/agents/suggestions/{Uri.EscapeDataString(id)}/dismiss", null, cancellationToken),
            cancellationToken);
    }

    internal static string AgentPath(string id)
    {
        return $"api/agents/{Uri.EscapeDataString(id)}";
    }
}
