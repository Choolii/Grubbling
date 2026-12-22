using Grubbling.Agents;
using Grubbling.Checks;
using Grubbling.DayPlans;
using Grubbling.Executor;
using Grubbling.HomeModel;
using Grubbling.Reviews;
using Grubbling.Rules;
using Grubbling.Switches;

namespace Grubbling.Timeline;

// Reads one local day of the timeline from the stores. Nothing is written here: the timeline is built on read, so the same
// facts are never kept twice. Transient: it reads the device names through DeviceLookup.
public sealed class TimelineReader(
    ActionLog log,
    GoalCheckStore checks,
    RuleRunStore runs,
    DeviceSwitchStore switches,
    AdjustmentCheckStore adjustments,
    DayReviewStore reviews,
    InstructionStore instructions,
    DeviceLookup lookup,
    AgentRunStore agentRuns)
{
    public async Task<TimelineDay> ReadAsync(DateOnly day, TimeZoneInfo zone, CancellationToken ct)
    {
        // Only the day's own records are looked at, so a device that is gone is looked up only when it mattered that day.
        var entries = (await log.ListAsync(ActionLog.MaxEntries, ct))
            .Where(entry => TimelineBuilder.IsOnDay(entry.TimeUtc, day, zone))
            .ToList();

        var goalChecks = (await checks.LoadAllAsync(ct))
            .Where(check => TimelineBuilder.IsOnDay(check.DeadlineUtc, day, zone))
            .ToList();

        var ruleRuns = (await runs.AllAsync(ct))
            .Where(run => TimelineBuilder.IsOnDay(run.FiredUtc, day, zone))
            .ToList();

        var deviceSwitches = (await switches.AllAsync(ct))
            .Where(item => TimelineBuilder.IsOnDay(item.TimeUtc, day, zone))
            .ToList();

        var lowerings = (await adjustments.LoadAllAsync(ct))
            .Where(check => TimelineBuilder.IsOnDay(check.EndedUtc, day, zone))
            .ToList();

        var agentRunsOfDay = (await agentRuns.AllAsync(ct))
            .Where(run => TimelineBuilder.IsOnDay(run.FinishedUtc, day, zone))
            .ToList();

        var review = (await reviews.LoadAsync(ct)).Days.FirstOrDefault(item => item.Day == day);
        var entityIds = EntityIdsOf(entries, goalChecks, ruleRuns, deviceSwitches, lowerings);
        var sources = new TimelineSources(
            entries,
            goalChecks,
            ruleRuns,
            deviceSwitches,
            await instructions.ListAsync(ct),
            review,
            await NamesAsync(entityIds, ct),
            lowerings,
            agentRunsOfDay);

        return new TimelineDay(day, review?.Score, TimelineBuilder.Build(day, zone, sources));
    }

    static List<string> EntityIdsOf(
        List<LogEntry> entries,
        List<GoalCheck> goalChecks,
        List<RuleRun> ruleRuns,
        List<DeviceSwitch> deviceSwitches,
        List<AdjustmentCheck> lowerings)
    {
        var ids = new List<string>();
        ids.AddRange(entries.Select(entry => entry.EntityId).OfType<string>());
        ids.AddRange(goalChecks.Select(check => check.EntityId));
        ids.AddRange(ruleRuns.SelectMany(run => run.Actions).Select(action => action.EntityId).OfType<string>());
        ids.AddRange(deviceSwitches.Select(item => item.EntityId));
        ids.AddRange(lowerings.Select(check => check.EntityId));
        return ids;
    }

    // The names come from the states Home Assistant has. A device that is gone has no name, and the timeline shows its id.
    async Task<Dictionary<string, string?>> NamesAsync(List<string> entityIds, CancellationToken ct)
    {
        var names = new Dictionary<string, string?>();
        foreach (var entityId in entityIds.Distinct())
        {
            var state = await lookup.FindStateAsync(entityId, ct);
            names[entityId] = state is null ? null : HomeOverview.ResolveName(state);
        }

        return names;
    }
}
