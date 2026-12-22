namespace Grubbling.DayPlans;

// What has been done towards one quota in the period that runs now (see AdjustmentQuota). One record per instruction,
// kept in quotas.json, so the count survives a restart. Written by QuotaCounter on every pass.
public sealed record QuotaRecord
{
    public string InstructionId { get; init; } = string.Empty;

    // The start of the period the count is for. A new period starts the count again at 0.
    public DateTimeOffset PeriodStartUtc { get; init; }

    // How much is done in the period, in the quota's unit.
    public decimal Done { get; init; }

    // The meter's reading on the last pass, in kWh. Null for hours, or before the first reading.
    public decimal? LastMeter { get; init; }

    // When the switch was last seen on, for hours. Null while it is off.
    public DateTimeOffset? LastSeenOnUtc { get; init; }

    // The switch the quota turns on. Kept here, so the switch of a paused or deleted instruction is still turned off.
    public string EntityId { get; init; } = string.Empty;

    // True while Grubbling has the switch on. False once it turned it off, or a person took it over.
    public bool IsOn { get; init; }

    // The start of the step Grubbling last turned the switch on for, so a switch a person turned off during a step stays off
    // until the next step. Null before the first step.
    public DateTimeOffset? StepStartUtc { get; init; }

    // When a call last failed. The switch is left alone until the retry time.
    public DateTimeOffset? LastTryUtc { get; init; }
}
