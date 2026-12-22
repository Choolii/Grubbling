namespace Grubbling.DayPlans;

// What Grubbling did with one device for one planned step, until the device is put back. One record per device, kept in
// adjustments.json so a change is still put back after a restart. A record with no AppliedValue changed nothing: it marks a
// step that was skipped (Note says why), or a call that failed (LastTryUtc says when it was last tried).
public sealed record AdjustmentRecord
{
    public string InstructionId { get; init; } = string.Empty;

    public string EntityId { get; init; } = string.Empty;

    public DateTimeOffset StepStartUtc { get; init; }

    public DateTimeOffset StepEndUtc { get; init; }

    // The setting Grubbling set. Null when the device was not changed.
    public decimal? AppliedValue { get; init; }

    // When the change really went through. The step may begin later than planned, for example after a restart. Null in a record
    // written before this was kept, and then the planned start stands in for it.
    public DateTimeOffset? AppliedUtc { get; init; }

    // When Grubbling last raised the setting, so a slow raise knows when it may go on (see RaisePace). Null before the first.
    public DateTimeOffset? RaisedUtc { get; init; }

    // True while the setting is raised back step by step after the step is over. AppliedValue is then how far it has come.
    public bool Returning { get; init; }

    // True when the change was put back before the step was over, because a guard stopped it. The step is then not set
    // again, so a guard sensor that drops out for a minute does not lower, raise and lower the device again.
    public bool EndedEarly { get; init; }

    // The setting to put back once the step is over.
    public decimal? ReturnValue { get; init; }

    // Why the step was skipped, in the words the card shows, such as "Sovrum Master is 19.8 °C, under 20 °C.".
    public string? Note { get; init; }

    public DateTimeOffset? LastTryUtc { get; init; }
}
