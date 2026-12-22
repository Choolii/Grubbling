using Grubbling.Rules;

namespace Grubbling.DayPlans;

// What the runner does with one device on this pass.
public enum AdjustmentOutcome
{
    // Nothing to do.
    Nothing,

    // The person changed the device by hand, so Grubbling does nothing to it until the override ends.
    Leave,

    // Set the planned value.
    Apply,

    // Do not lower or raise, because a guard sensor stops it. Recorded, so it is logged once per step.
    SkipGuard,

    // The setting to put back is not known, so the step is skipped. Recorded, so it is logged once per step.
    SkipNoSetting,

    // The planned step ended early, because a guard sensor stopped the lowering or the raise.
    RestoreEarly,

    // Put the setting back, because the step is over.
    Restore,

    // Raise the setting part of the way back, because it may only go up slowly.
    RestoreStep,

    // The person changed the device during the step, so the setting they chose stays. The record is dropped.
    DropByHand,

    // The record kept no setting to put back, so there is nothing to put back. The record is dropped without a call.
    Forget
}

// What the decision needs for one device now. Adjustment is null when its instruction is paused, deleted or no longer an
// adjustment. Step is the plan's step for it that covers now. Record is what Grubbling kept for the device, if anything.
// StopReason is the sentence that stops a lowering, or null when nothing does: a guard sensor, or a ready-by time whose
// lead window is open (see AdjustmentRunner). Both end a lowering the same way, so the decision needs no row of its own.
// PacedValue and PacedReturn are how far a slow raise may go now, towards the step and back. Null when nothing slows it.
// RaiseStopReason is the sentence that stops a raise: a guard sensor over the upper limit. It ends a raise the same way.
public sealed record AdjustmentSituation(
    string EntityId,
    Adjustment? Adjustment,
    DayPlanStep? Step,
    AdjustmentRecord? Record,
    bool Overridden,
    decimal? CurrentTarget,
    string? StopReason,
    string? RaiseStopReason = null,
    decimal? PacedValue = null,
    decimal? PacedReturn = null)
{
    // The setting the device has: the one Grubbling set, else the one it shows. A dry run changes only the first.
    public decimal? Level => Record?.AppliedValue ?? CurrentTarget;

    // What to set on this pass for the step. Only read while a step covers now.
    public decimal ValueNow => PacedValue ?? Step!.Value;

    // The setting the device goes back to: the one Grubbling kept, else the adjustment's normal value, else the device's
    // target now. A change of a device is always put back to this, so it is read before the first change.
    public decimal? Normal => Record?.ReturnValue ?? Adjustment?.NormalValue ?? CurrentTarget;
}

// Decides what to do with a device, from what the plan and the home say now. Pure, so every row is tested on its own.
public static class AdjustmentDecision
{
    public static AdjustmentOutcome Decide(AdjustmentSituation situation)
    {
        var covered = situation.Adjustment is not null && situation.Step is not null;
        if (!covered)
        {
            return Uncovered(situation);
        }

        // While the person has the device, Grubbling leaves it alone. Once the override ends, the plan is acted on again.
        if (situation.Overridden)
        {
            return AdjustmentOutcome.Leave;
        }

        return Covered(situation);
    }

    // No step covers now, so the device goes back, unless the person changed it by hand.
    static AdjustmentOutcome Uncovered(AdjustmentSituation situation)
    {
        var record = situation.Record;
        if (record is null)
        {
            return AdjustmentOutcome.Nothing;
        }

        // Only a record with a setting to put back may have changed the device. A skipped step has none.
        if (record.ReturnValue is null)
        {
            return AdjustmentOutcome.Forget;
        }

        return situation.Overridden ? AdjustmentOutcome.DropByHand : Back(situation, record);
    }

    // Straight back, or one step of the way when the setting may only go up slowly. Nothing while it waits for the next step.
    static AdjustmentOutcome Back(AdjustmentSituation situation, AdjustmentRecord record)
    {
        if (situation.PacedReturn is not { } next || next == record.ReturnValue)
        {
            return AdjustmentOutcome.Restore;
        }

        return next == situation.Level ? AdjustmentOutcome.Nothing : AdjustmentOutcome.RestoreStep;
    }

    // A step covers now. The device is set, or left as it is when it already has the planned value.
    static AdjustmentOutcome Covered(AdjustmentSituation situation)
    {
        var record = situation.Record;
        var step = situation.Step!;
        var changed = record?.AppliedValue is not null;
        var samePlanStep = record is not null && record.StepEndUtc == step.EndUtc;

        // A step that was ended early stays ended. The next plan may lower again, as a new step.
        if (samePlanStep && record!.EndedEarly)
        {
            return AdjustmentOutcome.Nothing;
        }

        if (situation.Normal is null)
        {
            return samePlanStep ? AdjustmentOutcome.Nothing : AdjustmentOutcome.SkipNoSetting;
        }

        // A lowering is stopped by the lower guard, and a raise by the upper one. A change that is already made is ended
        // early, and a step that was skipped is not logged again.
        if (StopReasonOf(situation, step.Value) is not null)
        {
            if (changed)
            {
                return AdjustmentOutcome.RestoreEarly;
            }

            return samePlanStep ? AdjustmentOutcome.Nothing : AdjustmentOutcome.SkipGuard;
        }

        // The same change, still running at the same value, is left alone. Anything else is set. A change to another step
        // is set without going back to the normal setting in between, so a back-to-back plan does not bounce.
        // A slow raise that waits for its next step has its value too, even when a new step has begun.
        var waits = situation.ValueNow != step.Value;
        if (changed && (samePlanStep || waits) && record!.AppliedValue == situation.ValueNow)
        {
            return AdjustmentOutcome.Nothing;
        }

        return AdjustmentOutcome.Apply;
    }

    // The reason that stops this step, by which way it goes from the normal setting. A step at the normal setting is never stopped.
    public static string? StopReasonOf(AdjustmentSituation situation, decimal value)
    {
        if (value < situation.Normal)
        {
            return situation.StopReason;
        }

        return value > situation.Normal ? situation.RaiseStopReason : null;
    }
}
