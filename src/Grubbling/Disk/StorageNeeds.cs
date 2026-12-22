using Grubbling.Agents;
using Grubbling.DayPlans;
using Grubbling.HomeModel;
using Grubbling.Rules;

namespace Grubbling.Disk;

// Reads the stores that say what the home needs, so the storage page, its endpoints and the agents all check the same
// things. It only reads.
public sealed class StorageNeeds(InstructionStore instructions, HomeStore home, DayPlanStore dayPlans)
{
    public async Task<NeedInputs> LoadAsync(CancellationToken ct = default)
    {
        var all = await instructions.ListAsync(ct);
        var data = await home.LoadAsync(ct);
        var plan = await dayPlans.LoadAsync(ct);

        return new NeedInputs(all, data.PriceSensorEntityId, WatchedBy(plan));
    }

    // The day plan watches entities, and a change in one of them makes a new plan. With no plan yet, nothing is watched.
    static List<string> WatchedBy(DayPlan? plan)
    {
        var entityIds = new List<string>();
        if (plan is null)
        {
            return entityIds;
        }

        foreach (var watch in plan.Watch)
        {
            entityIds.Add(watch.EntityId);
        }

        return entityIds;
    }
}
