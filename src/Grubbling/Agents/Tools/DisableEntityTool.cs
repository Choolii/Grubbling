using System.Text.Json;
using Grubbling.Disk;
using Grubbling.HomeAssistant;

namespace Grubbling.Agents;

// Asks the user to disable an entity the home does not need, such as a plug's voltage sensor, so it stops filling the disk.
// It always asks first, whatever the agent's act mode: nothing is disabled until the user approves. An entity that an
// instruction or the day plan uses is refused. The user can turn a disabled entity on again in Home Assistant.
public sealed class DisableEntityTool(
    AgentStore agents,
    StorageNeeds needs,
    HomeAssistantClient homeAssistant,
    AgentActionAsker asker,
    AskedAgainCheck askedAgain,
    AgentActLimits limits) : IAgentTool
{
    public const string ToolName = "disable_entity";

    public string Name => ToolName;

    public string Description => "Ask the user to disable an entity the home does not need, so it stops writing history. The user approves with one click.";

    public string Level => AgentToolLevels.Act;

    public JsonElement Parameters { get; } = AgentSchema.Parse("""
        {
          "type": "object",
          "properties": {
            "entityId": { "type": "string", "description": "The entity to disable, such as sensor.plug_voltage" },
            "reason": { "type": "string", "description": "Why, in one English sentence, at most 200 characters" }
          },
          "required": ["entityId", "reason"]
        }
        """);

    public async Task<string> RunAsync(JsonElement arguments, AgentToolContext context, CancellationToken ct)
    {
        var entityId = AgentArguments.Text(arguments, "entityId")?.Trim();
        if (string.IsNullOrWhiteSpace(entityId))
        {
            return AgentAnswer.Error("entityId is needed: the entity to disable.");
        }

        // The agent is read again, so a tool the user took away during the run counts at once.
        var agent = await agents.GetAsync(context.Agent.Id, ct);
        if (agent is null || agent.Status != AgentStatus.Active)
        {
            return AgentAnswer.Error("The agent is not active any more, so it may not act.");
        }

        var problem = EntityDisableRules.Problem(agent, entityId, context.AreaOf(entityId), await needs.LoadAsync(ct));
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

        if (await askedAgain.ProblemAsync(entityId, AgentActionServices.DisableEntity, context.Zone, ct) is { } repeat)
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
            Service = AgentActionServices.DisableEntity,
            Reason = reason
        };

        return await asker.AskAsync(agent, context, request, ct);
    }
}
