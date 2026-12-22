namespace Grubbling.Inventory;

// Cuts the groups into calls for the AI. A home with up to 60 groups is one call. A bigger home is split by area, so each
// call talks about one part of the house. Groups with no area get calls of their own. Pure.
public static class InventoryBatches
{
    public const int MaxGroupsPerCall = 60;

    public static List<List<FactGroup>> Split(List<FactGroup> groups)
    {
        if (groups.Count == 0)
        {
            return [];
        }

        if (groups.Count <= MaxGroupsPerCall)
        {
            return [groups.ToList()];
        }

        var batches = new List<List<FactGroup>>();
        var current = new List<FactGroup>();

        foreach (var area in AreasOf(groups))
        {
            if (area.Count > MaxGroupsPerCall)
            {
                // An area too big for one call is cut into calls of its own. The call before it is finished first.
                if (current.Count > 0)
                {
                    batches.Add(current);
                }

                batches.AddRange(Chunks(area));
                current = new List<FactGroup>();
                continue;
            }

            // Whole areas share a call while they fit, so the AI sees a part of the house in one go.
            if (current.Count + area.Count > MaxGroupsPerCall)
            {
                batches.Add(current);
                current = new List<FactGroup>();
            }

            current.AddRange(area);
        }

        if (current.Count > 0)
        {
            batches.Add(current);
        }

        var withoutArea = groups.Where(group => group.Area is null).ToList();
        batches.AddRange(Chunks(withoutArea));
        return batches;
    }

    // The groups of each area, areas in alphabetical order. Groups with no area are not here.
    static List<List<FactGroup>> AreasOf(List<FactGroup> groups)
    {
        return groups
            .Where(group => group.Area is not null)
            .GroupBy(group => group.Area!)
            .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.ToList())
            .ToList();
    }

    static List<List<FactGroup>> Chunks(List<FactGroup> groups)
    {
        var chunks = new List<List<FactGroup>>();
        for (var start = 0; start < groups.Count; start += MaxGroupsPerCall)
        {
            chunks.Add(groups.Skip(start).Take(MaxGroupsPerCall).ToList());
        }

        return chunks;
    }
}
