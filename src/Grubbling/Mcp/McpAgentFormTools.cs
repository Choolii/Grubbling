using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Server;
using Grubbling.Agents;
using Grubbling.Llm;
using Grubbling.Web;

namespace Grubbling.Mcp;

// The forms of the Agents page and the AI jobs on the AI settings as MCP tools: create an agent, change an agent, and set
// which model does each AI job. Each tool calls the page's own API (see McpApi). A change runs through McpChanges: only a
// client with the right may, and it is written on the timeline. A field left out keeps its saved value, as on the page.
[McpServerToolType]
public sealed class McpAgentFormTools
{
    static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [McpServerTool(Name = "create_agent", ReadOnly = false)]
    [Description("Creates an agent, the same as Save on a new agent on the Agents page. Its checks run first, and nothing is saved when one fails. Needs the client's right to change Grubbling.")]
    public static Task<string> CreateAgentAsync(
        McpApi api,
        McpChanges changes,
        [Description("The agent's name, in the user's words.")] string name,
        [Description("What the agent should do, in the user's words.")] string mission,
        [Description("An AI model id from the AI settings. Left out uses the drafting model.")] string? model_id = null,
        [Description("A five-field cron expression, from suggest_agent_cron. Left out means none.")] string? cron = null,
        [Description("Tool names, from list_agent_tools.")] string[]? tools = null,
        [Description("active or paused. Left out means active.")] string? status = null,
        [Description("How many scheduled runs a day may start. Left out means 24.")] int? max_runs_per_day = null,
        [Description("How many tool calls one run may make. Left out means 15.")] int? max_tool_calls = null,
        [Description("true when the agent may see the whole home. Left out means false.")] bool? whole_home = null,
        [Description("Room names the agent may see, from list_agent_areas.")] string[]? areas = null,
        [Description("Device ids the agent may see, from list_entity_areas.")] string[]? entity_ids = null,
        [Description("ask_first or act_directly. Left out means ask_first.")] string? act_mode = null,
        [Description("JSON list of times, such as [{\"at\":\"06:30\",\"days\":[\"mon\"]}]. Days left out means every day.")] string? schedule = null,
        [Description("JSON list of events, such as [{\"kind\":\"grubbling\",\"event\":\"new_prices\"}].")] string? events = null,
        [Description("JSON list of device rights, such as [{\"entityId\":\"light.kitchen\",\"services\":[\"turn_on\"]}].")] string? actions = null,
        [Description("JSON list of notify service ids, from list_notify_services.")] string? notify_targets = null,
        [Description("JSON list of instruction ids the agent may pause and resume, from list_instructions.")] string? instructions = null,
        CancellationToken cancellationToken = default)
    {
        var edits = new AgentEdits(
            name, mission, model_id, cron, tools, status, max_runs_per_day, max_tool_calls, whole_home, areas, entity_ids,
            act_mode, schedule, events, actions, notify_targets, instructions);
        return changes.RunAsync($"Created agent {name}", () => PostNewAsync(api, edits, cancellationToken), cancellationToken);
    }

    [McpServerTool(Name = "update_agent", ReadOnly = false)]
    [Description("Changes an agent, the same as Save on the Agents page. Only the fields given change; the others keep their saved value. A text field given as an empty string is cleared. Its checks run first. Needs the client's right to change Grubbling.")]
    public static Task<string> UpdateAgentAsync(
        McpApi api,
        McpChanges changes,
        [Description("The agent id, from list_agents.")] string id,
        [Description("The agent's name, in the user's words.")] string? name = null,
        [Description("What the agent should do, in the user's words.")] string? mission = null,
        [Description("An AI model id from the AI settings. An empty string uses the drafting model.")] string? model_id = null,
        [Description("A five-field cron expression, from suggest_agent_cron. An empty string means none.")] string? cron = null,
        [Description("Tool names, from list_agent_tools.")] string[]? tools = null,
        [Description("active or paused.")] string? status = null,
        [Description("How many scheduled runs a day may start.")] int? max_runs_per_day = null,
        [Description("How many tool calls one run may make.")] int? max_tool_calls = null,
        [Description("true when the agent may see the whole home.")] bool? whole_home = null,
        [Description("Room names the agent may see, from list_agent_areas.")] string[]? areas = null,
        [Description("Device ids the agent may see, from list_entity_areas.")] string[]? entity_ids = null,
        [Description("ask_first or act_directly.")] string? act_mode = null,
        [Description("JSON list of times, such as [{\"at\":\"06:30\",\"days\":[\"mon\"]}]. Days left out means every day.")] string? schedule = null,
        [Description("JSON list of events, such as [{\"kind\":\"grubbling\",\"event\":\"new_prices\"}].")] string? events = null,
        [Description("JSON list of device rights, such as [{\"entityId\":\"light.kitchen\",\"services\":[\"turn_on\"]}].")] string? actions = null,
        [Description("JSON list of notify service ids, from list_notify_services.")] string? notify_targets = null,
        [Description("JSON list of instruction ids the agent may pause and resume, from list_instructions.")] string? instructions = null,
        CancellationToken cancellationToken = default)
    {
        var edits = new AgentEdits(
            name, mission, model_id, cron, tools, status, max_runs_per_day, max_tool_calls, whole_home, areas, entity_ids,
            act_mode, schedule, events, actions, notify_targets, instructions);
        return changes.RunAsync($"Changed agent {id}", () => PutChangedAsync(api, id, edits, cancellationToken), cancellationToken);
    }

    [McpServerTool(Name = "set_ai_jobs", ReadOnly = false)]
    [Description("Sets which AI model does each job, the same as the AI jobs on the AI settings. A job left out keeps its model. An empty string sets it back to the drafting model. Needs the client's right to change Grubbling.")]
    public static Task<string> SetAiJobsAsync(
        McpApi api,
        McpChanges changes,
        [Description("The model id that drafts instructions, from the AI settings.")] string? draft_model_id = null,
        [Description("The model id that learns price sensors. An empty string means the drafting model.")] string? learn_model_id = null,
        [Description("The model id that writes the daily review. An empty string means the drafting model.")] string? review_model_id = null,
        [Description("The model id that plans the day. An empty string means the drafting model.")] string? plan_model_id = null,
        [Description("The model id that goes through the home's devices. An empty string means the drafting model.")] string? inventory_model_id = null,
        CancellationToken cancellationToken = default)
    {
        return changes.RunAsync(
            "Changed the AI jobs",
            () => PutJobsAsync(api, new JobsEdit(draft_model_id, learn_model_id, review_model_id, plan_model_id, inventory_model_id), cancellationToken),
            cancellationToken);
    }

    // The fields the caller gave. A field left out is null, and keeps the agent's own value, or the default of a new agent.
    sealed record AgentEdits(
        string? Name,
        string? Mission,
        string? ModelId,
        string? Cron,
        string[]? Tools,
        string? Status,
        int? MaxRunsPerDay,
        int? MaxToolCalls,
        bool? WholeHome,
        string[]? Areas,
        string[]? EntityIds,
        string? ActMode,
        string? Schedule,
        string? Events,
        string? Actions,
        string? NotifyTargets,
        string? Instructions);

    sealed record JobsEdit(string? Draft, string? Learn, string? Review, string? Plan, string? Inventory);

    static async Task<string> PostNewAsync(McpApi api, AgentEdits edits, CancellationToken ct)
    {
        var form = TryFormFor(new Agent(), edits, out var problem);
        return form is null ? problem : await api.PostAsync("api/agents", form, ct);
    }

    // The saved agent is read first, so the fields left out keep their values. A failed read is the answer, and nothing is sent.
    static async Task<string> PutChangedAsync(McpApi api, string id, AgentEdits edits, CancellationToken ct)
    {
        var answer = await api.GetAsync(McpAgentTools.AgentPath(id), ct);
        if (McpApi.IsError(answer))
        {
            return answer;
        }

        var current = JsonSerializer.Deserialize<AgentView>(answer, JsonOptions)!.Agent;
        var form = TryFormFor(current, edits, out var problem);
        return form is null ? problem : await api.PutAsync(McpAgentTools.AgentPath(id), form, ct);
    }

    // The jobs the page saves. The current jobs are read, so a job left out keeps its model.
    static async Task<string> PutJobsAsync(McpApi api, JobsEdit edits, CancellationToken ct)
    {
        var answer = await api.GetAsync("api/providers", ct);
        if (McpApi.IsError(answer))
        {
            return answer;
        }

        using var document = JsonDocument.Parse(answer);
        var current = JsonSerializer.Deserialize<AiJobs>(document.RootElement.GetProperty("jobs").GetRawText(), JsonOptions)!;
        var request = new JobsRequest(
            edits.Draft ?? current.DraftModelId,
            edits.Learn ?? current.LearnModelId,
            edits.Review ?? current.ReviewModelId,
            edits.Plan ?? current.PlanModelId,
            edits.Inventory ?? current.InventoryModelId);
        return await api.PutAsync("api/ai-jobs", request, ct);
    }

    // The form the page would send, or the problem when a list is not JSON. Nothing is sent for a problem.
    static AgentForm? TryFormFor(Agent current, AgentEdits edits, out string problem)
    {
        problem = string.Empty;
        try
        {
            return FormFor(current, edits);
        }
        catch (JsonException ex)
        {
            problem = BadRequest(ex.Message);
            return null;
        }
    }

    static AgentForm FormFor(Agent current, AgentEdits edits)
    {
        return new AgentForm(
            edits.Name ?? current.Name,
            edits.Mission ?? current.Mission,
            edits.ModelId ?? current.ModelId,
            ReadList<AgentSchedule>(edits.Schedule, "schedule") ?? current.Schedule,
            ScopeFor(current.Scope, edits),
            edits.Tools?.ToList() ?? current.Tools,
            edits.Status ?? current.Status,
            edits.MaxRunsPerDay ?? current.MaxRunsPerDay,
            edits.MaxToolCalls ?? current.MaxToolCalls,
            ReadList<AgentEvent>(edits.Events, "events") ?? current.Events,
            ReadList<string>(edits.NotifyTargets, "notify_targets") ?? current.NotifyTargets,
            ReadList<AgentActionRight>(edits.Actions, "actions") ?? current.Actions,
            edits.ActMode ?? current.ActMode,
            ReadList<string>(edits.Instructions, "instructions") ?? current.Instructions,
            edits.Cron ?? current.Cron);
    }

    static AgentScope ScopeFor(AgentScope current, AgentEdits edits)
    {
        return new AgentScope
        {
            WholeHome = edits.WholeHome ?? current.WholeHome,
            Areas = edits.Areas?.ToList() ?? current.Areas,
            EntityIds = edits.EntityIds?.ToList() ?? current.EntityIds
        };
    }

    // A list of objects comes as JSON text. Blank means left out. A text that is not a list fails with its name in the reason.
    static List<T>? ReadList<T>(string? json, string name)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<List<T>>(json, JsonOptions) ?? [];
        }
        catch (JsonException ex)
        {
            throw new JsonException($"{name} is not a JSON list: {ex.Message}", ex);
        }
    }

    // The same shape as the errors of McpApi, so the AI reads a refused input the way it reads a refused change.
    static string BadRequest(string message)
    {
        return JsonSerializer.Serialize(new { mcpError = 400, answer = new { error = message } });
    }
}
