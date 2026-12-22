using Grubbling.HomeAssistant;
using Grubbling.HomeModel;
using Grubbling.Rules;

namespace Grubbling.Agents;

// How entities look to an agent, and which entities an instruction is about. The scope is checked against these ids.
public static class AgentEntities
{
    // One entity in a short form, as find_entities lists it.
    public static object Line(EntityState state, AgentToolContext context)
    {
        return new
        {
            entityId = state.EntityId,
            name = HomeOverview.ResolveName(state),
            area = context.AreaOf(state.EntityId),
            state = state.State,
            unit = HomeOverview.ReadText(state, "unit_of_measurement")
        };
    }

    // Every entity an instruction names: the rule's triggers, conditions and actions, a goal's device, and an adjustment's
    // device and guard sensors.
    public static List<string> OfInstruction(Instruction instruction)
    {
        var ids = new List<string?>();

        if (instruction.Rule is { } rule)
        {
            ids.AddRange(rule.AllTriggers.Select(trigger => trigger.EntityId));
            ids.AddRange((rule.Conditions ?? []).Select(condition => condition.EntityId));
            ids.AddRange((rule.Conditions ?? []).SelectMany(condition => condition.AnyOf ?? []).Select(condition => condition.EntityId));
            ids.AddRange((rule.Actions ?? []).Select(action => action.EntityId));
        }

        if (instruction.Goal is not null)
        {
            ids.Add(instruction.Goal.EntityId);
        }

        if (instruction.Adjustment is not null)
        {
            ids.Add(instruction.Adjustment.EntityId);
            ids.AddRange(instruction.Adjustment.GuardSensorIds);
        }

        return ids.OfType<string>().ToList();
    }
}
