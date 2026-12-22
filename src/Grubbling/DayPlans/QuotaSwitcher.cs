using Microsoft.Extensions.Logging;
using Grubbling.Executor;
using Grubbling.HomeModel;
using Grubbling.Rules;

namespace Grubbling.DayPlans;

// Turns the quota switches on for the day plan's steps, and when a period would end short without them, and off when the
// step is over or the amount is done. The planner calls it on every pass, after the expensive switches. Every pass counts
// what the quota got since the last one, so the count is kept whether or not the switch is on. Every call goes through
// ServiceRunner, so dry run, protection, overrides and the log work as for any other call. Transient: it holds the
// service runner, which is transient too.
public sealed class QuotaSwitcher(
    DayPlanStore plans,
    InstructionStore instructions,
    QuotaStore quotas,
    DeviceLookup devices,
    OverrideTracker overrides,
    ServiceRunner runner,
    TimeProvider timeProvider,
    ILogger<QuotaSwitcher> logger)
{
    // A call that failed is tried again after this long, as for the other adjustments.
    public static readonly TimeSpan RetryAfter = AdjustmentActions.RetryAfter;

    public async Task RunAsync(TimeZoneInfo zone, CancellationToken ct)
    {
        var nowUtc = timeProvider.GetUtcNow();
        var plan = await plans.LoadAsync(ct);
        var active = await ActiveAsync(ct);
        var records = await quotas.ListAsync(ct);

        // One quota failing does not stop the others, so each is checked on its own.
        foreach (var instructionId in InstructionIds(active, records))
        {
            await SafeRun.RunAsync(() => RunInstructionAsync(instructionId, plan, active, records, zone, nowUtc, ct), logger, LogLevel.Error, ct,
                "The quota of {InstructionId} could not be carried out. It is checked again in a minute.", instructionId);
        }
    }

    async Task RunInstructionAsync(
        string instructionId,
        DayPlan? plan,
        List<Instruction> active,
        List<QuotaRecord> records,
        TimeZoneInfo zone,
        DateTimeOffset nowUtc,
        CancellationToken ct)
    {
        var instruction = active.FirstOrDefault(item => item.Id == instructionId);
        var stored = records.FirstOrDefault(item => item.InstructionId == instructionId);
        var entityId = instruction?.Adjustment?.EntityId ?? stored?.EntityId ?? string.Empty;
        if (string.IsNullOrWhiteSpace(entityId))
        {
            return;
        }

        var state = await devices.FindStateAsync(entityId, ct);
        var isOn = state?.State == "on";
        var pass = new QuotaPass(instructionId, entityId, instruction?.Adjustment?.Quota, zone, nowUtc);
        var counted = await CountAsync(pass, stored, isOn, ct);
        var record = counted?.Record ?? stored;
        if (record is null)
        {
            return;
        }

        var situation = new QuotaSituation(
            Active: instruction is not null,
            Step: instruction is null || plan is null ? null : CoveringNow(plan, instructionId, nowUtc),
            Status: counted?.Status,
            Record: record,
            Overridden: await overrides.IsOverriddenAsync(entityId, nowUtc, ct),
            IsOn: isOn);

        // A call that failed waits for its retry time. Counting goes on, as it does not call Home Assistant.
        if (IsWaiting(record, nowUtc))
        {
            return;
        }

        await ActAsync(pass, situation, record, ct);
    }

    // Counts what the quota got since the last pass, and saves the count. An instruction that is not active is not counted:
    // its switch is only put off. Null for that case.
    async Task<QuotaCount?> CountAsync(QuotaPass pass, QuotaRecord? stored, bool isOn, CancellationToken ct)
    {
        if (pass.Quota is not { } quota)
        {
            return null;
        }

        var period = QuotaProgress.PeriodOf(pass.NowUtc, pass.Zone, quota.EveryDays);
        var meter = await MeterKwhAsync(quota, ct);
        var counted = QuotaCounter.Next(pass.InstructionId, quota, period, stored, meter, isOn, pass.NowUtc) with { EntityId = pass.EntityId };
        await quotas.PutAsync(counted, ct);
        return new QuotaCount(counted, QuotaProgress.StatusOf(quota, period, counted, pass.NowUtc));
    }

    // The meter's reading in kWh for a kWh quota. Null for hours, and when the meter has no reading now.
    async Task<decimal?> MeterKwhAsync(AdjustmentQuota quota, CancellationToken ct)
    {
        if (quota.Unit != QuotaUnits.Kwh || string.IsNullOrWhiteSpace(quota.MeterSensorId))
        {
            return null;
        }

        return QuotaMeter.KwhOf(await devices.FindStateAsync(quota.MeterSensorId, ct));
    }

    async Task ActAsync(QuotaPass pass, QuotaSituation situation, QuotaRecord record, CancellationToken ct)
    {
        switch (QuotaDecision.Decide(situation))
        {
            case QuotaOutcome.TurnOn:
                await TurnOnAsync(pass, situation, record, ct);
                break;

            case QuotaOutcome.TurnOff:
                await TurnOffAsync(pass, situation, record, ct);
                break;

            case QuotaOutcome.HandOver:
                await quotas.PutAsync(record with { IsOn = false }, ct);
                break;
        }
    }

    async Task TurnOnAsync(QuotaPass pass, QuotaSituation situation, QuotaRecord record, CancellationToken ct)
    {
        var reason = QuotaWords.TurnOn(situation.Step, situation.Status!, pass.Quota!, pass.Zone);
        var outcome = await CallAsync(pass, "turn_on", reason, isRestore: false, ct);
        if (!IsChanged(outcome))
        {
            // The step is not marked as turned on, so the retry still turns it on.
            await quotas.PutAsync(record with { LastTryUtc = pass.NowUtc }, ct);
            return;
        }

        // A switch turned on only because the period would end short keeps the step it was turned on for before.
        var stepStart = situation.Step?.StartUtc ?? record.StepStartUtc;
        await quotas.PutAsync(record with { IsOn = true, StepStartUtc = stepStart, LastTryUtc = null }, ct);
    }

    // Turning off puts the switch back, so it is allowed after the instruction was paused. The count is kept, so a paused
    // quota picks up where it left off.
    async Task TurnOffAsync(QuotaPass pass, QuotaSituation situation, QuotaRecord record, CancellationToken ct)
    {
        var reason = TurnOffReason(pass, situation);
        var outcome = await CallAsync(pass, "turn_off", reason, isRestore: true, ct);
        var next = IsChanged(outcome)
            ? record with { IsOn = false, LastTryUtc = null }
            : record with { LastTryUtc = pass.NowUtc };
        await quotas.PutAsync(next, ct);
    }

    static string TurnOffReason(QuotaPass pass, QuotaSituation situation)
    {
        if (!situation.Active)
        {
            return QuotaWords.Inactive;
        }

        if (situation.Status is { Reached: true } && pass.Quota is { } quota)
        {
            return QuotaWords.Reached(quota);
        }

        return QuotaWords.StepOver;
    }

    async Task<ActionOutcome> CallAsync(QuotaPass pass, string service, string reason, bool isRestore, CancellationToken ct)
    {
        var request = new ActionRequest
        {
            InstructionId = pass.InstructionId,
            Service = $"{pass.EntityId.Split('.')[0]}.{service}",
            EntityId = pass.EntityId,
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

    static bool IsWaiting(QuotaRecord record, DateTimeOffset nowUtc)
    {
        return record.LastTryUtc is { } tried && nowUtc - tried < RetryAfter;
    }

    async Task<List<Instruction>> ActiveAsync(CancellationToken ct)
    {
        var all = await instructions.ListAsync(ct);
        return ActiveAdjustments.Of(all)
            .Where(instruction => instruction.Adjustment!.Quota is not null)
            .ToList();
    }

    // Every active quota, and every instruction whose switch Grubbling still has on. The switch of a paused or deleted
    // instruction must still be turned off.
    static List<string> InstructionIds(List<Instruction> active, List<QuotaRecord> records)
    {
        return active
            .Select(item => item.Id)
            .Concat(records.Where(item => item.IsOn).Select(item => item.InstructionId))
            .Distinct()
            .ToList();
    }

    static DayPlanStep? CoveringNow(DayPlan plan, string instructionId, DateTimeOffset nowUtc)
    {
        return plan.Steps.FirstOrDefault(step =>
            step.InstructionId == instructionId && step.StartUtc <= nowUtc && nowUtc < step.EndUtc);
    }

    // What one pass knows about one quota instruction. Quota is null when the instruction is not active.
    sealed record QuotaPass(string InstructionId, string EntityId, AdjustmentQuota? Quota, TimeZoneInfo Zone, DateTimeOffset NowUtc);

    // The record after this pass's count, with where the quota stands.
    sealed record QuotaCount(QuotaRecord Record, QuotaStatus Status);
}
