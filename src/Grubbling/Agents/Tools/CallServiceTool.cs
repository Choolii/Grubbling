using System.Text.Json;
using Grubbling.Executor;
using Grubbling.HomeModel;

namespace Grubbling.Agents;

// Calls a service on a device the agent has a right to (see AgentActionRules). The checks run in this order, and the first that
// fails answers an error: the right, the data, the protection, then the caps. The device decides the rest. The agent acts directly
// when the user allowed it on that device, and asks the user first otherwise. Either way the call goes through ServiceRunner.
public sealed class CallServiceTool(AgentStore agents, DeviceLookup devices, ServiceRunner runner, AgentActionAsker asker, AgentActLimits limits) : IAgentTool
{
    public const string ToolName = "call_service";

    public string Name => ToolName;

    public string Description => "Call a service on a device the agent may act on, such as climate.set_temperature. Asks the user first, unless the device allows acting directly.";

    public string Level => AgentToolLevels.Act;

    public JsonElement Parameters { get; } = AgentSchema.Parse("""
        {
          "type": "object",
          "properties": {
            "entityId": { "type": "string", "description": "The device, such as climate.sauna" },
            "service": { "type": "string", "description": "The service, such as climate.set_temperature" },
            "data": { "type": "object", "description": "Optional, such as {\"temperature\": 21}" },
            "reason": { "type": "string", "description": "Why, in one English sentence, at most 200 characters" }
          },
          "required": ["entityId", "service", "reason"]
        }
        """);

    public async Task<string> RunAsync(JsonElement arguments, AgentToolContext context, CancellationToken ct)
    {
        var entityId = AgentArguments.Text(arguments, "entityId")?.Trim();
        var service = AgentArguments.Text(arguments, "service")?.Trim();
        if (string.IsNullOrWhiteSpace(entityId) || string.IsNullOrWhiteSpace(service))
        {
            return AgentAnswer.Error("entityId and service are needed: the device and the service, such as switch.turn_on.");
        }

        var reason = AgentArguments.Text(arguments, "reason")?.Trim() ?? string.Empty;
        if (AgentActReason.Problem(reason) is { } reasonProblem)
        {
            return reasonProblem;
        }

        var data = DataOf(arguments);

        // The agent is read again, so a right the user took away, or a mode they changed, during the run counts at once.
        var agent = await agents.GetAsync(context.Agent.Id, ct);
        if (agent is null || agent.Status != AgentStatus.Active)
        {
            return AgentAnswer.Error("The agent is not active any more, so it may not act.");
        }

        // 1. The agent may call this service on this device.
        if (!AgentActionRules.IsListed(agent, entityId, service))
        {
            return AgentAnswer.Error($"The agent may not call {service} on {entityId}. Only the devices and services in its rights are allowed.");
        }

        // 2. The data is only what the table allows for the device's domain.
        if (AgentActionData.FindProblem(AgentActionTable.DomainOf(entityId), data) is { } dataProblem)
        {
            return AgentAnswer.Error(dataProblem);
        }

        // 3. Protection is read now, so a device protected after the run began is not touched.
        var device = await devices.FindDeviceAsync(entityId, ct);
        if (device is null)
        {
            return AgentAnswer.Error($"{entityId} is not a device Grubbling knows.");
        }

        if (device.IsProtected)
        {
            return AgentAnswer.Error($"{device.Name} is protected, so the agent does not touch it.");
        }

        // 4. The caps for the run and for the day.
        if (await limits.ProblemAsync(context, ct) is { } capProblem)
        {
            return AgentAnswer.Error(capProblem);
        }

        context.CountAction();

        var direct = agent.ActMode == AgentActModes.ActDirectly && device.Profile?.AgentsMayAct == true;
        if (context.TestRun)
        {
            return AgentAnswer.Json(new { ok = true, testRun = true, wouldDo = direct ? "directly" : "ask first" });
        }

        var call = new AgentActionRequest
        {
            EntityId = entityId,
            Service = service,
            Data = DictionaryOf(data),
            Reason = reason
        };

        if (!direct)
        {
            return await asker.AskAsync(agent, context, call, ct);
        }

        return await CallNowAsync(context, call, ct);
    }

    // The call goes through ServiceRunner, so dry run, a manual change, protection and the log all apply as they do for an instruction.
    async Task<string> CallNowAsync(AgentToolContext context, AgentActionRequest call, CancellationToken ct)
    {
        var result = await runner.RunWithReasonAsync(new ActionRequest
        {
            InstructionId = string.Empty,
            AgentId = context.Agent.Id,
            Service = call.Service,
            EntityId = call.EntityId,
            Data = call.Data,
            Reason = call.Reason
        }, ct);

        return AgentAnswer.Json(new { ok = true, outcome = OutcomeWord(result.Outcome), why = result.Why });
    }

    // The words the AI reads. An overridden call is a skipped one, and the why says it was a manual change.
    static string OutcomeWord(ActionOutcome outcome)
    {
        return outcome switch
        {
            ActionOutcome.Ran => "ran",
            ActionOutcome.DryRun => "dry_run",
            ActionOutcome.Failed => "failed",
            _ => "skipped"
        };
    }

    // The data object, or null when the call sends none. A value that is not an object is left for the data check to refuse.
    static JsonElement? DataOf(JsonElement arguments)
    {
        if (arguments.ValueKind != JsonValueKind.Object || !arguments.TryGetProperty("data", out var data))
        {
            return null;
        }

        return data.ValueKind == JsonValueKind.Null ? null : data.Clone();
    }

    static Dictionary<string, JsonElement>? DictionaryOf(JsonElement? data)
    {
        if (data is null)
        {
            return null;
        }

        return data.Value.EnumerateObject().ToDictionary(property => property.Name, property => property.Value.Clone());
    }
}
