using System.Collections.Concurrent;

namespace Grubbling.Planner;

// The latest plan of each goal, and the key it was made under, kept in RAM. A restart forgets them, so every goal is
// planned once after a start. That costs little, and no plan can outlive the instruction it came from.
public sealed class PlannerStatus
{
    readonly ConcurrentDictionary<string, Remembered> remembered = new();

    public GoalPlan? Get(string instructionId)
    {
        return remembered.GetValueOrDefault(instructionId)?.Plan;
    }

    public string? KeyOf(string instructionId)
    {
        return remembered.GetValueOrDefault(instructionId)?.Key;
    }

    public void Remember(GoalPlan plan, string key)
    {
        remembered[plan.InstructionId] = new Remembered(plan, key);
    }

    // Sorted by instruction id, so the list is the same from one request to the next.
    public List<GoalPlan> List()
    {
        return remembered.Values
            .Select(item => item.Plan)
            .OrderBy(plan => plan.InstructionId, StringComparer.Ordinal)
            .ToList();
    }

    // Forgets every goal that is not in the list, such as one that was paused or deleted.
    public void KeepOnly(IEnumerable<string> instructionIds)
    {
        var keep = instructionIds.ToHashSet();
        var gone = remembered.Keys.Where(id => !keep.Contains(id)).ToList();

        foreach (var id in gone)
        {
            remembered.TryRemove(id, out _);
        }
    }

    sealed record Remembered(GoalPlan Plan, string Key);
}
