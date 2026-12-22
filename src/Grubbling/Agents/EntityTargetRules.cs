namespace Grubbling.Agents;

// The checks every entity action shares, whatever the tool does: the id names one entity, the agent may see it, and the home
// does not need it. Pure. Each tool checks its own tool first, then calls this.
public static class EntityTargetRules
{
    // Null when the entity may be acted on. Otherwise the sentence the AI, or the user, reads.
    // area is the entity's room in Home Assistant. needs is what the home needs, see NeededEntities.
    public static string? Problem(Agent agent, string entityId, string? area, NeedInputs needs)
    {
        if (!entityId.Contains('.'))
        {
            return $"'{entityId}' is not an entity id, such as sensor.plug_voltage.";
        }

        if (!agent.Scope.Covers(entityId, area))
        {
            return $"{entityId} is not in this agent's scope.";
        }

        var reason = NeededEntities.ReasonFor(entityId, needs);
        if (reason is not null)
        {
            return $"{entityId} is needed. {reason}, so it stays on.";
        }

        return null;
    }
}
