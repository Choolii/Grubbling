namespace Grubbling.DayPlans;

// What really happened when one lowering ended: the device was put back, ended early, or was left because the person
// changed it by hand. Written when the step ends, so the timeline and the daily review can say how it went. Kept in
// adjustment-checks.json for 30 days.
public sealed record AdjustmentCheck
{
    public string InstructionId { get; init; } = string.Empty;

    public string EntityId { get; init; } = string.Empty;

    // The step as the plan had it. The start is the planned start, which is when the step began to cover the device.
    public DateTimeOffset StepStartUtc { get; init; }

    public DateTimeOffset PlannedEndUtc { get; init; }

    // When the step really ended. An early end differs from the planned one.
    public DateTimeOffset EndedUtc { get; init; }

    public decimal AppliedValue { get; init; }

    public decimal ReturnValue { get; init; }

    // One of AdjustmentHow.
    public string How { get; init; } = string.Empty;

    // The average price over the step as it ran, and over the whole local day. Null when the prices do not cover them.
    public decimal? AveragePrice { get; init; }

    public decimal? DayAveragePrice { get; init; }

    // The price unit, such as SEK/kWh. Null when no prices are known.
    public string? Unit { get; init; }

    // The lowest reading of any guard sensor from the step's start to its end. Null when no guard sensor has a reading.
    public LowestGuardReading? LowestGuard { get; init; }

    // Dry run switches nothing, so the device was not really lowered. The check says so.
    public bool DryRun { get; init; }
}

// The coldest reading of a guard sensor during a lowering, with the sensor's name.
public sealed record LowestGuardReading(string Name, decimal Value);

// How a lowering ended. Plain words, because they are stored in the file and read by the AI.
public static class AdjustmentHow
{
    public const string Restored = "restored";

    public const string EndedEarly = "ended_early";

    public const string Manual = "manual";
}
