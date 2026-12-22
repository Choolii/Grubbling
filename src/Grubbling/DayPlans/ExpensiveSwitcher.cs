using Microsoft.Extensions.Logging;
using Grubbling.Executor;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;
using Grubbling.Rules;

namespace Grubbling.DayPlans;

// Turns the switches that are on when it is expensive (see Adjustment.OnWhenExpensive) on for the day plan's steps, and
// off after them. The planner calls it on every pass, after the day plan. Like RunSwitcher, a pass looks at what should
// be true now, so a missed pass is made up on the next one. Every call goes through ServiceRunner, so dry run,
// protection, overrides and the log work as for any other call. Transient: it holds the service runner, which is
// transient too.
public sealed class ExpensiveSwitcher(
    DayPlanStore plans,
    InstructionStore instructions,
    SwitchStore switches,
    DeviceLookup devices,
    OverrideTracker overrides,
    ServiceRunner runner,
    TimeProvider timeProvider,
    ILogger<ExpensiveSwitcher> logger)
{
    // A call that failed is tried again after this long, as for the other adjustments.
    public static readonly TimeSpan RetryAfter = AdjustmentActions.RetryAfter;

    const string StepOverReason = "The expensive stretch is over.";

    const string InactiveReason = "The instruction is no longer active, so the switch is turned off.";

    public async Task RunAsync(CancellationToken ct)
    {
        var nowUtc = timeProvider.GetUtcNow();
        var plan = await plans.LoadAsync(ct);
        var active = await ActiveAsync(ct);
        var records = await switches.ListAsync(ct);

        // One device failing does not stop the others, so each is checked on its own.
        foreach (var entityId in DeviceIds(active, records))
        {
            await SafeRun.RunAsync(() => RunDeviceAsync(entityId, plan, active, records, nowUtc, ct), logger, LogLevel.Error, ct,
                "The switch {EntityId} could not be checked. It is checked again in a minute.", entityId);
        }
    }

    async Task RunDeviceAsync(string entityId, DayPlan? plan, List<Instruction> active, List<SwitchRecord> records, DateTimeOffset nowUtc, CancellationToken ct)
    {
        var record = records.FirstOrDefault(item => item.EntityId == entityId);
        if (record?.LastTryUtc is { } tried && nowUtc - tried < RetryAfter)
        {
            return;
        }

        var instruction = active.FirstOrDefault(item => item.Adjustment?.EntityId == entityId);
        var state = await devices.FindStateAsync(entityId, ct);

        var situation = new SwitchSituation(
            Active: instruction is not null,
            Step: instruction is null || plan is null ? null : CoveringNow(plan, instruction.Id, nowUtc),
            Record: record,
            Overridden: await overrides.IsOverriddenAsync(entityId, nowUtc, ct),
            IsOn: state?.State == "on");

        var instructionId = instruction?.Id ?? record?.InstructionId ?? string.Empty;
        switch (SwitchDecision.Decide(situation))
        {
            case SwitchOutcome.TurnOn:
                await TurnOnAsync(entityId, instructionId, situation.Step!, record, nowUtc, ct);
                break;

            case SwitchOutcome.TurnOff:
                var reason = situation.Active ? StepOverReason : InactiveReason;
                await TurnOffAsync(entityId, instructionId, record!, situation.Active, reason, nowUtc, ct);
                break;

            case SwitchOutcome.HandOver:
                await switches.PutAsync(record! with { IsOn = false }, ct);
                break;
        }
    }

    async Task TurnOnAsync(string entityId, string instructionId, DayPlanStep step, SwitchRecord? record, DateTimeOffset nowUtc, CancellationToken ct)
    {
        var outcome = await CallAsync(instructionId, entityId, "turn_on", step.Reason, isRestore: false, ct);
        if (IsChanged(outcome))
        {
            var on = new SwitchRecord { InstructionId = instructionId, EntityId = entityId, IsOn = true, StepStartUtc = step.StartUtc };
            await switches.PutAsync(on, ct);
            return;
        }

        // The step is not marked as turned on, so the retry still turns it on.
        var kept = record ?? new SwitchRecord { InstructionId = instructionId, EntityId = entityId };
        await switches.PutAsync(kept with { LastTryUtc = nowUtc }, ct);
    }

    // Turning off puts the switch back, so it is allowed after the instruction was paused.
    async Task TurnOffAsync(string entityId, string instructionId, SwitchRecord record, bool active, string reason, DateTimeOffset nowUtc, CancellationToken ct)
    {
        var outcome = await CallAsync(instructionId, entityId, "turn_off", reason, isRestore: true, ct);
        if (!IsChanged(outcome))
        {
            await switches.PutAsync(record with { LastTryUtc = nowUtc }, ct);
            return;
        }

        // A switch whose instruction is gone needs no record any more.
        if (!active)
        {
            await switches.DropAsync(entityId, ct);
            return;
        }

        await switches.PutAsync(record with { IsOn = false, LastTryUtc = null }, ct);
    }

    async Task<ActionOutcome> CallAsync(string instructionId, string entityId, string service, string reason, bool isRestore, CancellationToken ct)
    {
        var request = new ActionRequest
        {
            InstructionId = instructionId,
            Service = $"{entityId.Split('.')[0]}.{service}",
            EntityId = entityId,
            Reason = reason,
            IsRestore = isRestore
        };

        return await runner.RunAsync(request, ct);
    }

    // A dry run counts as a call that went through, so the record shows the switch on and off.
    static bool IsChanged(ActionOutcome outcome)
    {
        return outcome is ActionOutcome.Ran or ActionOutcome.DryRun;
    }

    async Task<List<Instruction>> ActiveAsync(CancellationToken ct)
    {
        var all = await instructions.ListAsync(ct);
        return ActiveAdjustments.Of(all)
            .Where(instruction => instruction.Adjustment!.OnWhenExpensive)
            .ToList();
    }

    // Every switch an active instruction names, and every switch Grubbling still has on. A switch of a paused or deleted
    // instruction must still be turned off.
    static List<string> DeviceIds(List<Instruction> active, List<SwitchRecord> records)
    {
        return active
            .Select(item => item.Adjustment!.EntityId)
            .Concat(records.Where(item => item.IsOn).Select(item => item.EntityId))
            .Where(entityId => !string.IsNullOrWhiteSpace(entityId))
            .Select(entityId => entityId!)
            .Distinct()
            .ToList();
    }

    static DayPlanStep? CoveringNow(DayPlan plan, string instructionId, DateTimeOffset nowUtc)
    {
        return plan.Steps.FirstOrDefault(step =>
            step.InstructionId == instructionId && step.StartUtc <= nowUtc && nowUtc < step.EndUtc);
    }
}
