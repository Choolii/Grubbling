using Grubbling.Agents;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;
using Grubbling.Llm;
using Grubbling.Rules;

namespace Grubbling.Web;

// The agents over HTTP: the list and the page's edits, a test run that waits for its answer, and the run log.
// Nothing here changes a device. A run can only read, and write a note.
public static class AgentEndpoints
{
    // What a run asked for on the page says it was.
    const string TestTrigger = "Test run";

    public static WebApplication MapAgentEndpoints(this WebApplication app)
    {
        app.MapGet("/api/agents", ListAsync);
        app.MapGet("/api/agents/tools", ToolsAsync);
        app.MapGet("/api/agents/built-in", BuiltInAsync);
        app.MapGet("/api/agents/areas", AreasAsync);
        app.MapGet("/api/agents/entity-areas", EntityAreasAsync);
        app.MapGet("/api/agents/notify-services", NotifyServicesAsync);
        app.MapGet("/api/agents/act-services", ActServicesAsync);
        app.MapGet("/api/agents/{id}", GetAsync);
        app.MapPost("/api/agents", CreateAsync);
        app.MapGet("/api/agents/ready-made", ListReadyMade);
        app.MapPost("/api/agents/ready-made/{key}", CreateReadyMadeAsync);
        app.MapPut("/api/agents/{id}", UpdateAsync);
        app.MapDelete("/api/agents/{id}", DeleteAsync);
        app.MapPost("/api/agents/{id}/pause", PauseAsync);
        app.MapPost("/api/agents/{id}/resume", ResumeAsync);
        app.MapPost("/api/agents/{id}/run", RunAsync);
        app.MapGet("/api/agents/{id}/runs", ListRunsAsync);
        app.MapGet("/api/agents/{id}/runs/{runId}", GetRunAsync);

        return app;
    }

    static async Task<IResult> ListAsync(AgentStore agents, AgentRunStore runs, HomeClock clock, TimeProvider time, CancellationToken ct)
    {
        var views = new List<AgentView>();
        foreach (var agent in await agents.ListAsync(ct))
        {
            views.Add(await ViewAsync(agent, runs, clock, time, ct));
        }

        return Results.Ok(views);
    }

    static async Task<IResult> GetAsync(string id, AgentStore agents, AgentRunStore runs, HomeClock clock, TimeProvider time, CancellationToken ct)
    {
        var agent = await agents.GetAsync(id, ct);
        if (agent is null)
        {
            return NoAgent(id);
        }

        return Results.Ok(await ViewAsync(agent, runs, clock, time, ct));
    }

    // The agents the page offers ready-made (see ReadyMadeAgents), without their forms.
    static IResult ListReadyMade()
    {
        return Results.Ok(ReadyMadeAgents.All.Select(agent => new { agent.Key, agent.Name, agent.Description }));
    }

    // A ready-made agent, made and checked like any other agent.
    static Task<IResult> CreateReadyMadeAsync(
        string key,
        AgentStore agents,
        AgentRunStore runs,
        AgentToolbox toolbox,
        ProviderStore providers,
        HomeAssistantClient homeAssistant,
        DeviceLookup devices,
        InstructionStore instructions,
        HomeClock clock,
        TimeProvider time,
        CancellationToken ct)
    {
        var readyMade = ReadyMadeAgents.Find(key);
        if (readyMade is null)
        {
            return Task.FromResult(Results.NotFound(new { error = $"There is no ready-made agent '{key}'." }));
        }

        return CreateAsync(readyMade.Form, agents, runs, toolbox, providers, homeAssistant, devices, instructions, clock, time, ct);
    }

    // The checks run before anything is saved, so a refused agent is never stored half-made.

    static async Task<IResult> CreateAsync(
        AgentForm form,
        AgentStore agents,
        AgentRunStore runs,
        AgentToolbox toolbox,
        ProviderStore providers,
        HomeAssistantClient homeAssistant,
        DeviceLookup devices,
        InstructionStore instructions,
        HomeClock clock,
        TimeProvider time,
        CancellationToken ct)
    {
        var agent = new Agent();
        AgentForms.Apply(form, agent);

        var problem = await ProblemAsync(agent, toolbox, providers, homeAssistant, devices, instructions, agents, clock, time, ct);
        if (problem is not null)
        {
            return Refused(problem);
        }

        await agents.SaveAsync(agent, ct);
        return Results.Ok(await ViewAsync(agent, runs, clock, time, ct));
    }

    static async Task<IResult> UpdateAsync(
        string id,
        AgentForm form,
        AgentStore agents,
        AgentRunStore runs,
        AgentToolbox toolbox,
        ProviderStore providers,
        HomeAssistantClient homeAssistant,
        DeviceLookup devices,
        InstructionStore instructions,
        HomeClock clock,
        TimeProvider time,
        CancellationToken ct)
    {
        var agent = await agents.GetAsync(id, ct);
        if (agent is null)
        {
            return NoAgent(id);
        }

        AgentForms.Apply(form, agent);

        var problem = await ProblemAsync(agent, toolbox, providers, homeAssistant, devices, instructions, agents, clock, time, ct);
        if (problem is not null)
        {
            return Refused(problem);
        }

        await agents.SaveAsync(agent, ct);
        return Results.Ok(await ViewAsync(agent, runs, clock, time, ct));
    }

    // The agent's runs go with it. A run that is waiting in the queue finds no agent and does nothing.
    static async Task<IResult> DeleteAsync(
        string id,
        AgentStore agents,
        AgentRunStore runs,
        AgentNoteStore notes,
        AgentMessageStore messages,
        CancellationToken ct)
    {
        var deleted = await agents.DeleteAsync(id, ct);
        if (!deleted)
        {
            return NoAgent(id);
        }

        await runs.DeleteForAgentAsync(id, ct);
        await notes.DeleteForAgentAsync(id, ct);
        await messages.DeleteForAgentAsync(id, ct);
        return Results.NoContent();
    }

    static Task<IResult> PauseAsync(string id, AgentStore agents, AgentRunStore runs, HomeClock clock, TimeProvider time, CancellationToken ct)
    {
        return SetStatusAsync(id, AgentStatus.Paused, agents, runs, clock, time, ct);
    }

    static Task<IResult> ResumeAsync(string id, AgentStore agents, AgentRunStore runs, HomeClock clock, TimeProvider time, CancellationToken ct)
    {
        return SetStatusAsync(id, AgentStatus.Active, agents, runs, clock, time, ct);
    }

    static async Task<IResult> SetStatusAsync(
        string id,
        string status,
        AgentStore agents,
        AgentRunStore runs,
        HomeClock clock,
        TimeProvider time,
        CancellationToken ct)
    {
        var agent = await agents.GetAsync(id, ct);
        if (agent is null)
        {
            return NoAgent(id);
        }

        agent.Status = status;
        await agents.SaveAsync(agent, ct);
        return Results.Ok(await ViewAsync(agent, runs, clock, time, ct));
    }

    // A test run waits for its answer. The agent is reserved while it runs, so a scheduled run cannot start on top of it.
    static async Task<IResult> RunAsync(string id, AgentStore agents, AgentQueue queue, AgentRunner runner, CancellationToken ct)
    {
        var agent = await agents.GetAsync(id, ct);
        if (agent is null)
        {
            return NoAgent(id);
        }

        if (!queue.TryReserve(agent.Id))
        {
            return Results.Conflict(new { error = "This agent is already running or waiting to run." });
        }

        try
        {
            var run = await runner.RunAsync(agent, TestTrigger, testRun: true, ct);
            return Results.Ok(run);
        }
        finally
        {
            queue.Release(agent.Id);
        }
    }

    // The runs come newest first, without their steps. The steps are read one run at a time.
    static async Task<IResult> ListRunsAsync(string id, AgentStore agents, AgentRunStore runs, ProviderStore providers, CancellationToken ct)
    {
        if (await agents.GetAsync(id, ct) is null)
        {
            return NoAgent(id);
        }

        var list = await runs.ListAsync(id, ct);
        var models = (await providers.LoadAsync(ct)).Models;
        return Results.Ok(AgentRunRow.ListOf(list, models));
    }

    // Also for Grubbling itself, whose runs the chat opens to show what a step found.
    static async Task<IResult> GetRunAsync(string id, string runId, AgentChatRuns chats, AgentRunStore runs, CancellationToken ct)
    {
        if (await chats.FindAsync(id, ct) is null)
        {
            return NoAgent(id);
        }

        var run = await runs.GetAsync(id, runId, ct);
        if (run is null)
        {
            return Results.NotFound(new { error = $"No run '{runId}' for this agent." });
        }

        return Results.Ok(run);
    }

    // The five AI jobs, listed with the agents. They are read from the stores, so the list never calls Home Assistant or the AI.
    static async Task<IResult> BuiltInAsync(BuiltInAgentsView view, CancellationToken ct)
    {
        return Results.Ok(await view.ListAsync(ct));
    }

    static IResult ToolsAsync(AgentToolbox toolbox)
    {
        // The always-on tools are not listed: every agent has them, so there is nothing to pick.
        var tools = toolbox.All
            .Where(tool => !AgentToolbox.IsAlwaysOn(tool.Name) && !AgentToolbox.MainOnly.Contains(tool.Name))
            .Select(tool => new AgentToolView(tool.Name, tool.Description, tool.Level))
            .ToList();
        return Results.Ok(tools);
    }

    // The area names a scope can pick from. They are read the way the tools read them, from Home Assistant, because a
    // scope matches by that name. Grubbling's own room names can differ from them.
    static async Task<IResult> AreasAsync(HomeAssistantClient homeAssistant, CancellationToken ct)
    {
        var areaOfEntity = await homeAssistant.GetEntityAreasAsync(ct);
        var names = areaOfEntity.Values.Distinct().Order().ToList();
        return Results.Ok(names);
    }

    // The room of each device, by Home Assistant's areas: the same source the save check uses, so the act form offers
    // exactly the devices the server will accept for a scope that names rooms.
    static async Task<IResult> EntityAreasAsync(HomeAssistantClient homeAssistant, CancellationToken ct)
    {
        return Results.Ok(await homeAssistant.GetEntityAreasAsync(ct));
    }

    // The notify services the form offers as targets. Home Assistant has to answer, so a failure is a 502 with its reason.
    static async Task<IResult> NotifyServicesAsync(HomeAssistantClient homeAssistant, CancellationToken ct)
    {
        try
        {
            return Results.Ok(await homeAssistant.GetNotifyServicesAsync(ct));
        }
        catch (HttpRequestException ex)
        {
            return Results.Json(new { error = $"Home Assistant failed: {ex.Message}" }, statusCode: StatusCodes.Status502BadGateway);
        }
    }

    // The agent as the page reads it. The home's zone is needed for the next run, and is null until it has been read.
    static async Task<AgentView> ViewAsync(Agent agent, AgentRunStore runs, HomeClock clock, TimeProvider time, CancellationToken ct)
    {
        var zone = await clock.TryZoneAsync(ct);
        return await AgentView.Of(agent, runs, zone, time.GetUtcNow(), ct);
    }

    // The problem with the agent as it would be saved, or null. The model ids are read here, since the checks cannot.
    // The rooms are read only when an event or an act right names a device, so a save without one never needs Home Assistant.
    // The zone is read only when a cron expression is set, for the same reason.
    static async Task<string?> ProblemAsync(
        Agent agent,
        AgentToolbox toolbox,
        ProviderStore providers,
        HomeAssistantClient homeAssistant,
        DeviceLookup devices,
        InstructionStore instructions,
        AgentStore agents,
        HomeClock clock,
        TimeProvider time,
        CancellationToken ct)
    {
        var data = await providers.LoadAsync(ct);
        var modelIds = data.Models.Select(model => model.Id).ToHashSet();

        var namesDevice = agent.Events.Any(ev => ev.Kind == AgentEventKinds.State) || agent.Actions.Count > 0;
        var areas = namesDevice ? await homeAssistant.GetEntityAreasAsync(ct) : null;
        var protectedIds = await ProtectedIdsAsync(agent, devices, ct);
        var instructionIds = (await instructions.ListAsync(ct)).Select(item => item.Id).ToHashSet();

        var cronClock = string.IsNullOrWhiteSpace(agent.Cron) ? null : await CronClockAsync(clock, time, ct);

        // The other saved agents are read for the links of the events. The agent itself is not in the list: its links are its own.
        var otherAgents = (await agents.ListAsync(ct)).Where(item => item.Id != agent.Id).ToList();
        return AgentRules.FindProblem(agent, toolbox.Names, modelIds, areas, protectedIds, instructionIds, cronClock, otherAgents);
    }

    static async Task<CronClock?> CronClockAsync(HomeClock clock, TimeProvider time, CancellationToken ct)
    {
        var zone = await clock.TryZoneAsync(ct);
        return zone is null ? null : new CronClock(zone, time.GetUtcNow());
    }

    // The devices of the act rights that are protected. A device Home Assistant does not know is not listed, and the call refuses it.
    static async Task<HashSet<string>> ProtectedIdsAsync(Agent agent, DeviceLookup devices, CancellationToken ct)
    {
        var protectedIds = new HashSet<string>();
        foreach (var right in agent.Actions)
        {
            if (string.IsNullOrWhiteSpace(right.EntityId))
            {
                continue;
            }

            var device = await devices.FindDeviceAsync(right.EntityId, ct);
            if (device?.IsProtected == true)
            {
                protectedIds.Add(right.EntityId);
            }
        }

        return protectedIds;
    }

    // The services an agent may call, by domain, from the one table in code. The agent page builds its choices from it.
    static IResult ActServicesAsync()
    {
        return Results.Ok(AgentActionTable.Services);
    }

    static IResult NoAgent(string id)
    {
        return Results.NotFound(new { error = $"No agent with id '{id}'." });
    }

    static IResult Refused(string problem)
    {
        return Results.BadRequest(new { error = problem });
    }
}

// One tool as the page lists it: its name, a line about it, and its level, read or note.
public sealed record AgentToolView(string Name, string Description, string Level);
