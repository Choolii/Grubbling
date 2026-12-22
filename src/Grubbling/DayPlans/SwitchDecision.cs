namespace Grubbling.DayPlans;

// What the switcher does with one switch that is on when it is expensive, on this pass.
public enum SwitchOutcome
{
    Nothing,

    // Turn the switch on for the planned step.
    TurnOn,

    // Turn the switch off: its step is over, or the instruction is no longer active.
    TurnOff,

    // A person changed the switch while Grubbling had it on, so it is theirs now. It is forgotten without a call.
    HandOver
}

// What the decision needs for one switch now. Active is false when its instruction is paused, deleted or changed into
// something else. Step is the planned step that covers now. IsOn is the switch's own state.
public sealed record SwitchSituation(
    bool Active,
    DayPlanStep? Step,
    SwitchRecord? Record,
    bool Overridden,
    bool IsOn);

// Decides what to do with a switch that is on when it is expensive. Grubbling only turns off what it turned on itself, so
// a switch a person turned on is never turned off by a plan. Pure, so every row is tested on its own.
public static class SwitchDecision
{
    public static SwitchOutcome Decide(SwitchSituation situation)
    {
        var record = situation.Record;
        if (situation.Overridden)
        {
            return record is { IsOn: true } ? SwitchOutcome.HandOver : SwitchOutcome.Nothing;
        }

        if (record is { IsOn: true })
        {
            return Covered(situation) ? SwitchOutcome.Nothing : SwitchOutcome.TurnOff;
        }

        if (!Covered(situation))
        {
            return SwitchOutcome.Nothing;
        }

        // This step was already turned on once. It ended early because a person turned the switch off.
        if (record?.StepStartUtc == situation.Step!.StartUtc)
        {
            return SwitchOutcome.Nothing;
        }

        // A switch that is already on is left alone: a person turned it on, so it is not Grubbling's to turn off.
        return situation.IsOn ? SwitchOutcome.Nothing : SwitchOutcome.TurnOn;
    }

    static bool Covered(SwitchSituation situation)
    {
        return situation.Active && situation.Step is not null;
    }
}
