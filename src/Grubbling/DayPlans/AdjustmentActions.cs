using System.Text.Json;
using Grubbling.Agents;
using Grubbling.Executor;
using Grubbling.Expectations;
using Grubbling.HomeModel;

namespace Grubbling.DayPlans;

// Makes the calls that set or put back a device, and writes the result to the device's record. Every call goes through
// ServiceRunner, so dry run, protection, overrides and the log work as they do for any other call.
public sealed class AdjustmentActions(
    ServiceRunner runner,
    AdjustmentStateStore states,
    AdjustmentCheckWriter checks,
    DeviceLookup devices,
    ActionLog log,
    AgentEvents events,
    EffectCheck effects,
    TimeProvider timeProvider)
{
    // A call that failed is tried again after this long. Trying on every pass would fill the log with the same failure.
    public static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(15);

    const string NoSettingNote = "Grubbling cannot read the setting to put back.";

    const string ByHandMessage = "You changed it by hand, so Grubbling leaves it as you set it.";

    // True while a failed call is waiting for its retry time.
    public static bool IsWaiting(AdjustmentRecord? record, DateTimeOffset nowUtc)
    {
        return record?.LastTryUtc is { } tried && nowUtc - tried < RetryAfter;
    }

    public async Task RunAsync(AdjustmentSituation situation, AdjustmentOutcome outcome, AdjustmentPass pass, CancellationToken ct)
    {
        switch (outcome)
        {
            case AdjustmentOutcome.Apply:
                await ApplyAsync(situation, ct);
                break;

            case AdjustmentOutcome.Restore:
                await RestoreAsync(situation, AdjustmentWords.Restored(situation.Record!.ReturnValue!.Value), AdjustmentHow.Restored, pass, ct);
                break;

            case AdjustmentOutcome.RestoreStep:
                await RestoreStepAsync(situation, pass, ct);
                break;

            case AdjustmentOutcome.RestoreEarly:
                await RestoreAsync(situation, AdjustmentWords.EndedEarly(StopReason(situation)), AdjustmentHow.EndedEarly, pass, ct);
                break;

            case AdjustmentOutcome.SkipGuard:
                await SkipAsync(situation, StopReason(situation), pass.Zone, ct);
                break;

            case AdjustmentOutcome.SkipNoSetting:
                await SkipAsync(situation, NoSettingNote, pass.Zone, ct);
                break;

            case AdjustmentOutcome.DropByHand:
                await DropByHandAsync(situation, pass, ct);
                break;

            case AdjustmentOutcome.Forget:
                await states.DropAsync(situation.EntityId, ct);
                break;
        }
    }

    // The planned value is set. The setting it goes back to was read before this first change (see AdjustmentSituation.Normal).
    async Task ApplyAsync(AdjustmentSituation situation, CancellationToken ct)
    {
        var step = situation.Step!;
        var value = situation.ValueNow;
        var outcome = await CallAsync(step.InstructionId, situation.EntityId, value, step.Reason, step.StartUtc, isRestore: false, ct);
        if (IsChanged(outcome))
        {
            var nowUtc = timeProvider.GetUtcNow();
            var raisedUtc = value > situation.Level ? nowUtc : situation.Record?.RaisedUtc;
            await states.PutAsync(RecordOf(situation) with { AppliedValue = value, AppliedUtc = nowUtc, ReturnValue = situation.Normal, RaisedUtc = raisedUtc }, ct);

            // Only a raise that really went out has an effect to wait for. A lowering is judged by the guards.
            if (outcome == ActionOutcome.Ran && value > situation.Normal)
            {
                effects.Expect(step.InstructionId, situation.EntityId, EffectCheck.Raised, situation.Adjustment?.Effect, timeProvider.GetUtcNow());
            }
            return;
        }

        // A change already made stays on record, so it is still put back. A call that failed may still have reached the
        // device, for example on a timeout. So the setting to put back is kept now, before a retry reads the device again
        // and mistakes the planned value for the normal one.
        var kept = situation.Record is { AppliedValue: not null } ? situation.Record : RecordOf(situation) with { ReturnValue = situation.Normal };
        await states.PutAsync(kept with { LastTryUtc = timeProvider.GetUtcNow() }, ct);
    }

    // The setting is put back. The record goes only when the call went through. Otherwise it waits for the retry time.
    // The check is written after the put-back, so a failure writing it never holds the device at the lowered setting.
    async Task RestoreAsync(AdjustmentSituation situation, string reason, string how, AdjustmentPass pass, CancellationToken ct)
    {
        var record = situation.Record!;
        var outcome = await CallAsync(record.InstructionId, situation.EntityId, record.ReturnValue!.Value, reason, null, isRestore: true, ct);
        if (IsChanged(outcome))
        {
            await ForgetChangeAsync(situation, how, ct);
            await WriteCheckAsync(record, how, situation, pass, ct);

            // After the put-back and the check, so an agent that reads them on its run finds them written.
            if (how == AdjustmentHow.EndedEarly)
            {
                await PublishEndedEarlyAsync(situation, ct);
            }

            return;
        }

        await states.PutAsync(record with { LastTryUtc = timeProvider.GetUtcNow() }, ct);
    }

    // The setting is raised part of the way back. The record stays, so the next pass goes on from here.
    async Task RestoreStepAsync(AdjustmentSituation situation, AdjustmentPass pass, CancellationToken ct)
    {
        var record = situation.Record!;
        var value = situation.PacedReturn!.Value;
        var outcome = await CallAsync(record.InstructionId, situation.EntityId, value, AdjustmentWords.RestoringSlowly(record.ReturnValue!.Value), null, isRestore: true, ct);
        var nowUtc = timeProvider.GetUtcNow();
        if (!IsChanged(outcome))
        {
            await states.PutAsync(record with { LastTryUtc = nowUtc }, ct);
            return;
        }

        await states.PutAsync(record with { AppliedValue = value, RaisedUtc = nowUtc, Returning = true, LastTryUtc = null }, ct);
        await WriteCheckAsync(record, AdjustmentHow.Restored, situation, pass, ct);
    }

    // A change has one check. One that is already on its way back had it written when it began to go back.
    async Task WriteCheckAsync(AdjustmentRecord record, string how, AdjustmentSituation situation, AdjustmentPass pass, CancellationToken ct)
    {
        if (!record.Returning)
        {
            await checks.WriteAsync(record, how, timeProvider.GetUtcNow(), situation.Adjustment, pass, ct);
        }
    }

    // A change that is put back is forgotten. One that ended early is kept as ended for the rest of its step, with the
    // reason for the card, so the next pass does not set it again.
    async Task ForgetChangeAsync(AdjustmentSituation situation, string how, CancellationToken ct)
    {
        if (how != AdjustmentHow.EndedEarly)
        {
            await states.DropAsync(situation.EntityId, ct);
            return;
        }

        var ended = RecordOf(situation) with { EndedEarly = true, Note = StopReason(situation) };
        await states.PutAsync(ended, ct);
    }

    // Why the step was stopped: the lower guard for a lowering, the upper one for a raise. Only called for a stopped step.
    static string StopReason(AdjustmentSituation situation)
    {
        return AdjustmentDecision.StopReasonOf(situation, situation.Step!.Value) ?? string.Empty;
    }

    // The device is named the way the timeline names it, so the agent's trigger reads like the line on the timeline.
    async Task PublishEndedEarlyAsync(AdjustmentSituation situation, CancellationToken ct)
    {
        var device = await devices.FindDeviceAsync(situation.EntityId, ct);
        var name = device?.Name ?? situation.EntityId;
        events.Publish(GrubblingEventKinds.LoweringEndedEarly, $"{name}: {AdjustmentWords.EndedEarly(StopReason(situation))}");
    }

    // The step is skipped. The record keeps the reason, so the same step is not logged again on the next pass.
    async Task SkipAsync(AdjustmentSituation situation, string note, TimeZoneInfo zone, CancellationToken ct)
    {
        var step = situation.Step!;
        await states.PutAsync(RecordOf(situation) with { Note = note }, ct);

        var entry = new LogEntry
        {
            TimeUtc = timeProvider.GetUtcNow(),
            Kind = LogKinds.Skipped,
            InstructionId = step.InstructionId,
            EntityId = situation.EntityId,
            Message = AdjustmentWords.Skipped(step.StartUtc, step.EndUtc, note, zone)
        };

        await log.AddAsync(entry, ct);
    }

    // The person changed the device during the step, so their setting stays and Grubbling forgets the change.
    async Task DropByHandAsync(AdjustmentSituation situation, AdjustmentPass pass, CancellationToken ct)
    {
        await states.DropAsync(situation.EntityId, ct);

        var entry = new LogEntry
        {
            TimeUtc = timeProvider.GetUtcNow(),
            Kind = LogKinds.Override,
            InstructionId = situation.Record!.InstructionId,
            EntityId = situation.EntityId,
            Message = ByHandMessage
        };

        await log.AddAsync(entry, ct);

        // After the log entry, so a slow check never holds back what the person sees.
        await WriteCheckAsync(situation.Record!, AdjustmentHow.Manual, situation, pass, ct);
    }

    // A set_temperature call, named by the device's domain, or set_value for a number. A device of another domain gets a
    // service that is not allowed, so ServiceRunner skips it and says why.
    async Task<ActionOutcome> CallAsync(
        string instructionId,
        string entityId,
        decimal temperature,
        string reason,
        DateTimeOffset? plannedUtc,
        bool isRestore,
        CancellationToken ct)
    {
        var domain = entityId.Split('.')[0];
        var (service, field) = domain == "number" ? ("set_value", "value") : ("set_temperature", "temperature");
        var request = new ActionRequest
        {
            InstructionId = instructionId,
            Service = $"{domain}.{service}",
            EntityId = entityId,
            Data = new Dictionary<string, JsonElement> { [field] = JsonSerializer.SerializeToElement(temperature) },
            Reason = reason,
            PlannedUtc = plannedUtc,
            IsRestore = isRestore
        };

        return await runner.RunAsync(request, ct);
    }

    // A dry run counts as a call that went through, so the record shows the change and its put-back.
    static bool IsChanged(ActionOutcome outcome)
    {
        return outcome is ActionOutcome.Ran or ActionOutcome.DryRun;
    }

    static AdjustmentRecord RecordOf(AdjustmentSituation situation)
    {
        var step = situation.Step!;
        return new AdjustmentRecord
        {
            InstructionId = step.InstructionId,
            EntityId = situation.EntityId,
            StepStartUtc = step.StartUtc,
            StepEndUtc = step.EndUtc,
            RaisedUtc = situation.Record?.RaisedUtc
        };
    }
}
