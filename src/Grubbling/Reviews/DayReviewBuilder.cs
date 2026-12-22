using Grubbling.Checks;
using Grubbling.DayPlans;
using Grubbling.Executor;
using Grubbling.HomeModel;
using Grubbling.Rules;
using Grubbling.Switches;

namespace Grubbling.Reviews;

// Reads what is already stored and makes one day's review from it. The AI is not asked here.
public sealed class DayReviewBuilder(
    GoalCheckStore checks,
    RuleRunStore runs,
    ActionLog log,
    InstructionStore instructions,
    DeviceSwitchStore switches,
    AdjustmentCheckStore adjustments,
    DeviceLookup lookup)
{
    public async Task<DayReview> BuildAsync(DateOnly day, TimeZoneInfo zone, DateTimeOffset nowUtc, CancellationToken ct)
    {
        var goalChecks = await checks.LoadAllAsync(ct);
        var deviceSwitches = await switches.AllAsync(ct);
        var lowerings = await adjustments.LoadAllAsync(ct);
        var sources = new ReviewSources(
            goalChecks,
            await runs.AllAsync(ct),
            await log.ListAsync(ActionLog.MaxEntries, ct),
            await instructions.ListAsync(ct),
            deviceSwitches,
            await NamesAsync(goalChecks, deviceSwitches, lowerings, ct),
            lowerings);

        return DayReviewMaker.Make(day, zone, sources, nowUtc);
    }

    // The names come from the states Home Assistant has. A device that is gone has no name, and the review shows its id.
    async Task<Dictionary<string, string?>> NamesAsync(
        List<GoalCheck> goalChecks,
        List<DeviceSwitch> deviceSwitches,
        List<AdjustmentCheck> lowerings,
        CancellationToken ct)
    {
        var entityIds = goalChecks.Select(check => check.EntityId)
            .Concat(deviceSwitches.Select(item => item.EntityId))
            .Concat(lowerings.Select(check => check.EntityId))
            .Distinct();

        var names = new Dictionary<string, string?>();
        foreach (var entityId in entityIds)
        {
            var state = await lookup.FindStateAsync(entityId, ct);
            names[entityId] = state is null ? null : HomeOverview.ResolveName(state);
        }

        return names;
    }
}
