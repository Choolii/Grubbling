namespace Grubbling.DayPlans;

// The AI's answer with its texts cut to length. A field the AI left out is null (or empty for a text), and the checks strike or drop it.
public sealed record ReadPlan(string Outlook, List<ReadStep> Steps, List<ReadWatch> Watch, List<ReadPeriod> Periods);

public sealed record ReadStep(
    string? InstructionId,
    string? Date,
    string? Start,
    string? End,
    decimal? Value,
    string Reason);

public sealed record ReadWatch(string? EntityId, decimal? Below, decimal? Above, string Reason);

// A period as the AI wrote it. Kind is as written, so the checks decide whether it is one they know.
public sealed record ReadPeriod(string? Date, string? Start, string? End, string? Kind);
