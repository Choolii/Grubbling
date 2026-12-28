using System.Text.Json;
using Grubbling.Disk;
using Grubbling.HomeAssistant;

namespace Grubbling.Agents;

// Asks the user to clear the history of an entity older than some days, for an entity the user wants to keep whose old history is
// large. It always asks first, whatever the agent's act mode: nothing is cleared until the user approves, and the recorder's
// history cannot be got back. An entity that the home needs is refused.
public sealed class PurgeHistoryTool(
    AgentStore agents,
    StorageNeeds needs,
    HomeAssistantClient homeAssistant,
    AgentActionAsker asker,
    AskedAgainCheck askedAgain,
    AgentActLimits limits) : IAgentTool
{
    public const string ToolName = "purge_history";

    public string Name => ToolName;

    public string Description => "Ask the user to clear the history of an entity older than some days, so the disk stops filling with its old data. The user approves with one click.";

    public string Level => AgentToolLevels.Act;

    public JsonElement Parameters { get; } = AgentSchema.Parse("""
        {
          "type": "object",
          "properties": {
            "entityId": { "type": "string", "description": "The entity whose old history to clear, such as sensor.plug_power" },
            "keepDays": { "type": "integer", "minimum": 2, "maximum": 365, "description": "The days of history to keep, from 2 to 365, such as 7" },
            "reason": { "type": "string", "description": "Why, in one English sentence, at most 200 characters" }
          },
          "required": ["entityId", "keepDays", "reason"]
        }
        """);

    public async Task<string> RunAsync(JsonElement arguments, AgentToolContext context, CancellationToken ct)
    {
        var entityId = AgentArguments.Text(arguments, "entityId")?.Trim();
        if (string.IsNullOrWhiteSpace(entityId))
        {
            return AgentAnswer.Error("entityId is needed: the entity whose old history to clear.");
        }

        // The agent is read again, so a tool the user took away during the run counts at once.
        var agent = await agents.GetAsync(context.Agent.Id, ct);
        if (agent is null || agent.Status != AgentStatus.Active)
        {
            return AgentAnswer.Error("The agent is not active any more, so it may not act.");
        }

        var keepDays = AgentArguments.Int(arguments, "keepDays");
        var problem = EntityPurgeRules.Problem(agent, entityId, context.AreaOf(entityId), keepDays, await needs.LoadAsync(ct));
        if (problem is not null)
        {
            return AgentAnswer.Error(problem);
        }

        if (!await homeAssistant.EntityExistsAsync(entityId, ct))
        {
            return AgentAnswer.Error($"Home Assistant has no entity {entityId}.");
        }

        var reason = AgentArguments.Text(arguments, "reason")?.Trim() ?? string.Empty;
        if (AgentActReason.Problem(reason) is { } reasonProblem)
        {
            return reasonProblem;
        }

        if (await askedAgain.ProblemAsync(entityId, AgentActionServices.PurgeHistory, context.Zone, ct) is { } repeat)
        {
            return AgentAnswer.Error(repeat);
        }

        if (await limits.ProblemAsync(context, ct) is { } capProblem)
        {
            return AgentAnswer.Error(capProblem);
        }

        context.CountAction();
        if (context.TestRun)
        {
            return AgentAnswer.Json(new { ok = true, testRun = true, wouldDo = "ask first" });
        }

        var request = new AgentActionRequest
        {
            EntityId = entityId,
            Service = AgentActionServices.PurgeHistory,
            Reason = reason,
            KeepDays = keepDays
        };

        return await asker.AskAsync(agent, context, request, ct);
    }
}
