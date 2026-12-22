namespace Grubbling.DayPlans;

// What the quota switcher does with one switch on this pass.
public enum QuotaOutcome
{
    Nothing,

    // Turn the switch on: a planned step covers now, or the period would end short without it.
    TurnOn,

    // Turn the switch off: its step is over, the amount is done, or the instruction is no longer active.
    TurnOff,

    // A person changed the switch while Grubbling had it on, so it is theirs now. It is forgotten without a call.
    HandOver
}

// What the decision needs for one quota switch now. Active is false when the instruction is paused, deleted or changed
// into something else. Step is the planned step that covers now. Status is where the quota stands, null without a quota.
// IsOn is the switch's own state.
public sealed record QuotaSituation(
    bool Active,
    DayPlanStep? Step,
    QuotaStatus? Status,
    QuotaRecord? Record,
    bool Overridden,
    bool IsOn);

// Decides what to do with a switch that a quota may turn on. Grubbling only turns off what it turned on itself, so a
// switch a person turned on is never turned off by a quota. Pure, so every rule is tested on its own.
public static class QuotaDecision
{
    public static QuotaOutcome Decide(QuotaSituation situation)
    {
        var record = situation.Record;
        if (situation.Overridden)
        {
            return record is { IsOn: true } ? QuotaOutcome.HandOver : QuotaOutcome.Nothing;
        }

        if (record is { IsOn: true })
        {
            return Wanted(situation) ? QuotaOutcome.Nothing : QuotaOutcome.TurnOff;
        }

        if (!Wanted(situation))
        {
            return QuotaOutcome.Nothing;
        }

        // The step was already turned on once and a person turned it off during it. It stays off until the next step.
        if (StepAlreadyTurnedOn(situation))
        {
            return QuotaOutcome.Nothing;
        }

        // A switch that is already on is left alone: a person turned it on, so it is not Grubbling's to turn off.
        return situation.IsOn ? QuotaOutcome.Nothing : QuotaOutcome.TurnOn;
    }

    // The switch is wanted while the instruction is active and the amount is not done, and either a step covers now or
    // the period would end short without the switch on now.
    static bool Wanted(QuotaSituation situation)
    {
        return situation.Active
            && situation.Status is { Reached: false } status
            && (situation.Step is not null || status.MustRunNow);
    }

    // A step is turned on once. It is only turned on again when the period would end short, so a switch a person turned
    // off during the step is not turned on again.
    static bool StepAlreadyTurnedOn(QuotaSituation situation)
    {
        return situation.Step is { } step
            && situation.Status is { MustRunNow: false }
            && situation.Record?.StepStartUtc == step.StartUtc;
    }
}
