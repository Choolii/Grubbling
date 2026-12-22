namespace Grubbling.Inventory;

// Joins the answers of several calls into one result, and keeps the approved groups when the user answers. Pure.
public static class InventoryMerge
{
    public static InventoryResult Merge(List<InventoryResult> results)
    {
        return new InventoryResult(
            results.SelectMany(result => result.Groups).ToList(),
            results.SelectMany(result => result.Concerns).Take(InventoryReader.MaxConcerns).ToList(),
            results.SelectMany(result => result.Questions).Take(InventoryReader.MaxQuestions).ToList());
    }

    // The new groups that do not overlap a decided (approved or dismissed) group. Such a group stays as it is, so the AI's new
    // answer cannot suggest the same devices again, and the user's choice is never undone by the AI.
    public static List<ResultGroup> WithoutApproved(List<InventoryGroup> approved, List<ResultGroup> groups)
    {
        var taken = approved
            .SelectMany(group => group.Entities)
            .Select(entity => entity.EntityId)
            .ToHashSet();

        return groups
            .Where(group => !group.EntityIds.Any(taken.Contains))
            .ToList();
    }
}

