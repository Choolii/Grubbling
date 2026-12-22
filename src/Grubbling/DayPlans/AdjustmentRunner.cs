using Microsoft.Extensions.Logging;
using Grubbling.Executor;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;
using Grubbling.Rules;

namespace Grubbling.DayPlans;

// Carries out the day plan for the adjustments, and puts each device back when its step is over. The planner calls it on
// every pass, after the day plan. A pass looks at what should be true now, so nothing is queued in advance: a lowering
// is checked against its guard at the moment it would run, and a pass that was missed is made up on the next one.
// Transient: it holds the runner and the actions, which are transient too.
public sealed class AdjustmentRunner(
    DayPlanStore plans,
    InstructionStore instructions,
    AdjustmentStateStore states,
    DeviceLookup devices,
    OverrideTracker overrides,
    AdjustmentActions actions,
    TimeProvider timeProvider,
    ILogger<AdjustmentRunner> logger)
{
    // The unit is the price unit the planner read on this pass. The checks of finished lowerings are read against it.
    public async Task RunAsync(TimeZoneInfo zone, string? unit, CancellationToken ct)
    {
        var nowUtc = timeProvider.GetUtcNow();
        var plan = await plans.LoadAsync(ct);
        var active = await ActiveAdjustmentsAsync(ct);
        var records = await states.ListAsync(ct);
        var pass = new AdjustmentPass(zone, unit);

        // One device failing does not stop the others, so each is checked on its own.
        foreach (var entityId in DeviceIds(active, records))
        {
            await SafeRun.RunAsync(() => RunDeviceAsync(entityId, plan, active, records, nowUtc, pass, ct), logger, LogLevel.Error, ct,
                "The adjustment of {EntityId} could not be carried out. It is checked again in a minute.", entityId);
        }
    }

    async Task RunDeviceAsync(
        string entityId,
        DayPlan? plan,
        List<Instruction> active,
        List<AdjustmentRecord> records,
        DateTimeOffset nowUtc,
        AdjustmentPass pass,
        CancellationToken ct)
    {
        var record = records.FirstOrDefault(item => item.EntityId == entityId);
        if (AdjustmentActions.IsWaiting(record, nowUtc))
        {
            return;
        }

        var instruction = active.FirstOrDefault(item => item.Adjustment?.EntityId == entityId);
        var step = instruction is null || plan is null ? null : CoveringNow(plan, instruction.Id, nowUtc);
        var changed = record?.AppliedValue is not null;
        var situation = new AdjustmentSituation(
            EntityId: entityId,
            Adjustment: instruction?.Adjustment,
            Step: step,
            Record: record,
            Overridden: await overrides.IsOverriddenAsync(entityId, nowUtc, ct),
            CurrentTarget: await TargetAsync(entityId, ct),
            StopReason: await StopProblemAsync(instruction?.Adjustment, step, changed, nowUtc, pass.Zone, ct),
            RaiseStopReason: await RaiseProblemAsync(instruction?.Adjustment, changed, nowUtc, ct));
        situation = Paced(situation, nowUtc, pass.Zone);

        var outcome = AdjustmentDecision.Decide(situation);
        await actions.RunAsync(situation, outcome, pass, ct);
    }

    // How far the device may go on this pass, towards the step's value or back to its setting (see RaisePace). A guard that
    // stops the lowering, such as a house that is too cold, sends the device straight back.
    static AdjustmentSituation Paced(AdjustmentSituation situation, DateTimeOffset nowUtc, TimeZoneInfo zone)
    {
        if (situation.Adjustment is not { Raise: { } raise } adjustment || situation.Level is not { } level)
        {
            return situation;
        }

        var isLate = ReadyByRule.Problem(adjustment.ReadyBy, adjustment.ReadyAtLeast, nowUtc, nowUtc, level, zone) is not null;
        var needed = isLate ? adjustment.ReadyAtLeast : null;
        var raisedUtc = situation.Record?.RaisedUtc;

        decimal? stepValue = situation.Step is { } step ? RaisePace.Next(step.Value, level, raise, raisedUtc, nowUtc, needed) : null;
        decimal? returnValue = situation.Record?.ReturnValue is { } back && situation.StopReason is null
            ? RaisePace.Next(back, level, raise, raisedUtc, nowUtc, needed)
            : null;
        return situation with { PacedValue = stepValue, PacedReturn = returnValue };
    }

    // A device that runs in turns is switched by RunSwitcher instead, a switch that is on when it is expensive by
    // ExpensiveSwitcher, and a quota's switch by QuotaSwitcher.
    async Task<List<Instruction>> ActiveAdjustmentsAsync(CancellationToken ct)
    {
        var all = await instructions.ListAsync(ct);
        return ActiveAdjustments.Of(all)
            .Where(instruction => instruction.Adjustment is { Runs: null, OnWhenExpensive: false, Quota: null })
            .ToList();
    }

    // Every device an active adjustment names, and every device that still has a record. A record of a paused or deleted
    // adjustment is how its device is put back, so its device must be checked too.
    static List<string> DeviceIds(List<Instruction> active, List<AdjustmentRecord> records)
    {
        return active
            .Select(item => item.Adjustment?.EntityId)
            .Concat(records.Select(item => item.EntityId))
            .Where(entityId => !string.IsNullOrWhiteSpace(entityId))
            .Select(entityId => entityId!)
            .Distinct()
            .ToList();
    }

    // The step of this adjustment that covers now. The plan's times are UTC, so they are compared as they are.
    static DayPlanStep? CoveringNow(DayPlan plan, string instructionId, DateTimeOffset nowUtc)
    {
        return plan.Steps.FirstOrDefault(step =>
            step.InstructionId == instructionId && step.StartUtc <= nowUtc && nowUtc < step.EndUtc);
    }

    // The setting the device has now. Null when Home Assistant does not report one.
    async Task<decimal?> TargetAsync(string entityId, CancellationToken ct)
    {
        var state = await devices.FindStateAsync(entityId, ct);
        return state is null ? null : SettingReadings.SettingOf(state);
    }

    // The sentence that stops a lowering, or null when nothing does. A guard sensor comes first. Then the ready-by time: a
    // lowering that is running when its lead window opens is ended, the same way the guard ends one. The moment now is
    // checked, so the lowering ends on the first pass after the window opens.
    async Task<string?> StopProblemAsync(Adjustment? adjustment, DayPlanStep? step, bool changed, DateTimeOffset nowUtc, TimeZoneInfo zone, CancellationToken ct)
    {
        if (adjustment is null)
        {
            return null;
        }

        var guard = await GuardProblemAsync(adjustment, changed, nowUtc, ct);
        if (guard is not null || step is null)
        {
            return guard;
        }

        return ReadyByRule.Problem(adjustment.ReadyBy, adjustment.ReadyAtLeast, nowUtc, nowUtc, step.Value, zone);
    }

    // The sentence that stops a lowering because of a guard sensor, or null when there is no guard or every guard sensor is fine.
    async Task<string?> GuardProblemAsync(Adjustment? adjustment, bool changed, DateTimeOffset nowUtc, CancellationToken ct)
    {
        if (adjustment is null || adjustment.GuardBelow is not { } below)
        {
            return null;
        }

        var readings = await ReadingsAsync(adjustment, changed, nowUtc, ct);
        return readings.Count == 0 ? null : AdjustmentGuard.Problem(readings, below);
    }

    // The sentence that stops a raise because a guard sensor is over the upper limit, or null when nothing does.
    async Task<string?> RaiseProblemAsync(Adjustment? adjustment, bool changed, DateTimeOffset nowUtc, CancellationToken ct)
    {
        if (adjustment is null || adjustment.GuardAbove is not { } above)
        {
            return null;
        }

        var readings = await ReadingsAsync(adjustment, changed, nowUtc, ct);
        return readings.Count == 0 ? null : AdjustmentGuard.RaiseProblem(readings, above);
    }

    // A sensor often drops out for a minute, for example when Home Assistant restarts. While a change is running, one that
    // just lost its number is left out for a while, so the change is not ended for nothing. A new change is never begun on it.
    async Task<List<GuardReading>> ReadingsAsync(Adjustment adjustment, bool changed, DateTimeOffset nowUtc, CancellationToken ct)
    {
        var readings = new List<GuardReading>();
        foreach (var sensorId in adjustment.GuardSensorIds ?? [])
        {
            var reading = await ReadingOfAsync(sensorId, ct);
            if (!changed || !AdjustmentGuard.JustDroppedOut(reading, nowUtc))
            {
                readings.Add(reading);
            }
        }

        return readings;
    }

    // A sensor the home does not show has no name to give, so it is called a guard sensor. Unavailable has no number.
    // A water tank as a guard reads its own current temperature (see DeviceReadings).
    async Task<GuardReading> ReadingOfAsync(string sensorId, CancellationToken ct)
    {
        var state = await devices.FindStateAsync(sensorId, ct);
        if (state is null)
        {
            return new GuardReading("A guard sensor", null);
        }

        return new GuardReading(HomeOverview.ResolveName(state), DeviceReadings.NumberOf(state), state.LastChanged);
    }
}
