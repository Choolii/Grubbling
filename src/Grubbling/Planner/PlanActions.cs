using Grubbling.Executor;

namespace Grubbling.Planner;

// Turns planned running blocks into the timed service calls the executor runs. Pure: the caller passes in the clock.
public static class PlanActions
{
    const string TurnOn = "turn_on";
    const string TurnOff = "turn_off";

    // The turn_off reason is fixed. The block's reason already says when the run is due, so this one does not repeat it.
    const string FinishedReason = "Planned running time is over, so Grubbling turns it off.";
    const string UnplannedReason = "Not a planned running time, so Grubbling turns it off.";

    // If a re-plan drops the turn_off of a device that is on, it would stay on. This delay turns it off soon.
    static readonly TimeSpan SafetyDelay = TimeSpan.FromMinutes(1);

    // Returns the actions still to come, soonest first. Actions at or before nowUtc are dropped, because they are
    // either done or not needed. A block that is running now keeps its turn_off.
    public static List<PlannedAction> Build(
        string instructionId,
        string entityId,
        string domain,
        List<PlannedBlock> blocks,
        bool deviceIsOnNow,
        DateTimeOffset nowUtc)
    {
        var merged = MergeTouching(blocks);
        var actions = new List<PlannedAction>();

        foreach (var block in merged)
        {
            actions.Add(Create(instructionId, entityId, domain, TurnOn, block.StartUtc, block.Reason));
            actions.Add(Create(instructionId, entityId, domain, TurnOff, block.EndUtc, FinishedReason));
        }

        if (deviceIsOnNow && !CoversFirstMinute(merged, nowUtc))
        {
            actions.Add(Create(instructionId, entityId, domain, TurnOff, nowUtc + SafetyDelay, UnplannedReason));
        }

        return actions
            .Where(action => action.AtUtc > nowUtc)
            .OrderBy(action => action.AtUtc)
            .ToList();
    }

    // Blocks that touch or overlap become one. That way the device never gets a turn_off and a turn_on at the same
    // instant. The first reason wins, which is the reason of the earliest block, because that is the one the user
    // reads first. Empty blocks are dropped, since they would give a turn_on and a turn_off at the same instant.
    static List<PlannedBlock> MergeTouching(List<PlannedBlock> blocks)
    {
        var usable = blocks.Where(IsNotEmpty).ToList();
        return BlockMerge.Merge(usable, block => block.StartUtc, block => block.EndUtc, (block, end) => block with { EndUtc = end });
    }

    static bool IsNotEmpty(PlannedBlock block)
    {
        return block.EndUtc > block.StartUtc;
    }

    // A block covers the first minute when it is running at some point from now to one minute from now. A block that
    // starts exactly one minute from now also counts, because its turn_on takes over at that moment. Adding a turn_off
    // there would clash with that turn_on.
    static bool CoversFirstMinute(List<PlannedBlock> blocks, DateTimeOffset nowUtc)
    {
        var firstMinuteEnd = nowUtc + SafetyDelay;
        return blocks.Any(block => block.StartUtc <= firstMinuteEnd && block.EndUtc > nowUtc);
    }

    static PlannedAction Create(string instructionId, string entityId, string domain, string service, DateTimeOffset atUtc, string reason)
    {
        return new PlannedAction
        {
            InstructionId = instructionId,
            AtUtc = atUtc,
            Service = $"{domain}.{service}",
            EntityId = entityId,
            Reason = reason
        };
    }
}
