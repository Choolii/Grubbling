namespace Grubbling.Agents;

// What an agent may see. The whole home, or the rooms and devices the user picked. Entities outside it are not answered.
public sealed class AgentScope
{
    public bool WholeHome { get; set; }

    // Room names as Home Assistant has them, such as "Bathroom".
    public List<string> Areas { get; set; } = [];

    public List<string> EntityIds { get; set; } = [];

    // Whether the agent may see this entity: the whole home, the entity by name, or an entity in one of its rooms.
    // The area is the entity's room in Home Assistant, or null when it has none.
    public bool Covers(string entityId, string? area)
    {
        if (WholeHome || EntityIds.Contains(entityId))
        {
            return true;
        }

        return area is not null && Areas.Contains(area, StringComparer.OrdinalIgnoreCase);
    }
}
