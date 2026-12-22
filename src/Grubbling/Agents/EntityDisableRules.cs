namespace Grubbling.Agents;

// When an agent may ask to disable an entity. Checked when it asks, and again when the user approves, since the home may
// have changed in between. Pure.
public static class EntityDisableRules
{
    // Null when the entity may be disabled. Otherwise the sentence the AI, or the user, reads.
    // area is the entity's room in Home Assistant. needs is what the home needs, see NeededEntities.
    public static string? Problem(Agent agent, string entityId, string? area, NeedInputs needs)
    {
        if (!agent.Tools.Contains(DisableEntityTool.ToolName))
        {
            return "The agent may no longer disable entities.";
        }

        return EntityTargetRules.Problem(agent, entityId, area, needs);
    }
}
