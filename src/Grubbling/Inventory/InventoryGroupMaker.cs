namespace Grubbling.Inventory;

// Turns the AI's groups into the groups a run keeps. The name, the area and the use line come from the facts the home
// gave, so the AI is not trusted with them. Pure.
public static class InventoryGroupMaker
{
    public static List<InventoryGroup> Make(List<ResultGroup> groups, InventoryFacts facts)
    {
        var names = facts.Groups
            .SelectMany(group => group.Entities)
            .GroupBy(entity => entity.EntityId)
            .ToDictionary(group => group.Key, group => group.First().Name);

        var homeGroupOf = new Dictionary<string, FactGroup>();
        foreach (var group in facts.Groups)
        {
            foreach (var entity in group.Entities)
            {
                homeGroupOf[entity.EntityId] = group;
            }
        }

        return groups.Select(group => Make(group, names, homeGroupOf)).ToList();
    }

    static InventoryGroup Make(ResultGroup group, Dictionary<string, string> names, Dictionary<string, FactGroup> homeGroupOf)
    {
        homeGroupOf.TryGetValue(group.MainEntityId, out var home);

        return new InventoryGroup
        {
            Title = group.Title,
            Area = home?.Area,
            Use = home?.Use,
            MainEntityId = group.MainEntityId,
            Entities = group.EntityIds
                .Select(entityId => new GroupEntity(entityId, names.GetValueOrDefault(entityId, entityId)))
                .ToList(),
            Suggestion = group.Suggestion,
            Reason = group.Reason
        };
    }
}
