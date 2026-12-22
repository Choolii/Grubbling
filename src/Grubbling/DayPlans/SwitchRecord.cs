namespace Grubbling.DayPlans;

// What Grubbling did last with a switch that is on when it is expensive (see Adjustment.OnWhenExpensive). One record per
// device, kept in switches.json, so a switch Grubbling turned on is still turned off after a restart.
public sealed record SwitchRecord
{
    public string InstructionId { get; init; } = string.Empty;

    public string EntityId { get; init; } = string.Empty;

    // True while Grubbling has the switch on. False once it turned it off, or a person took it over.
    public bool IsOn { get; init; }

    // The start of the step Grubbling last turned the switch on for. A step is turned on once, so a switch a person turned
    // off during it stays off until the next step. Null before the first step.
    public DateTimeOffset? StepStartUtc { get; init; }

    // When a call last failed. The switch is left alone until the retry time (see ExpensiveSwitcher.RetryAfter).
    public DateTimeOffset? LastTryUtc { get; init; }
}
