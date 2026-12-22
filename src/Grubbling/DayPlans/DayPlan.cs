namespace Grubbling.DayPlans;

// The newest plan for the home's adjustments. Kept in dayplan.json, and read by the Instructions page.
// The kept steps are carried out by AdjustmentRunner. Struck steps are what the plan left out. Watch items start a new plan when they come true.
public sealed record DayPlan(
    DateOnly Day,
    DateTimeOffset MadeAtUtc,
    string Trigger,
    string Outlook,
    List<DayPlanStep> Steps,
    List<DayPlanStrike> Struck,
    List<DayPlanWatch> Watch,
    bool FromAi,
    string? ModelName,
    string PriceFingerprint,
    string AdjustmentsKey)
{
    // The stretches the AI calls expensive or cheap, for the price chart. Empty when the AI marked none, and for an
    // old dayplan.json that was written before periods existed.
    public List<DayPlanPeriod> Periods { get; init; } = [];
}

// One planned change of one adjustment's device, from the start to the end. Value is the setting to go to. For a device
// that runs in turns, a step is one run. Cheap says the run lies in a stretch the plan calls cheap, so it may be longer.
// TurnsOn says the step switches a device on, with no setting (see Adjustment.OnWhenExpensive). Value is 0 then.
public sealed record DayPlanStep(
    string InstructionId,
    string EntityId,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    decimal Value,
    string Reason,
    bool Cheap = false,
    bool TurnsOn = false);

// A step the AI wrote that code did not allow. Summary says when and to what, as the AI wrote it. Reason says why it was struck.
public sealed record DayPlanStrike(string Summary, string Reason);

// A thing that would make the plan wrong. TrueWhenMade says whether it was already true when the plan was made, computed by
// code. Only a watch item that becomes true after that fires, so a condition that stays true does not make a new plan.
public sealed record DayPlanWatch(string EntityId, decimal? Below, decimal? Above, string Reason, bool TrueWhenMade = false);
