using Grubbling.DayPlans;

namespace Grubbling.Reviews;

// One lowering of a device by the day plan, as the daily review shows it. Name is the device's name, or null when Home
// Assistant does not know the device. GuardBelow is the temperature under which the lowering is stopped, when there is one.
public sealed record AdjustmentReview
{
    public string InstructionId { get; init; } = string.Empty;

    public string EntityId { get; init; } = string.Empty;

    public string? Name { get; init; }

    public DateTimeOffset StartUtc { get; init; }

    public DateTimeOffset PlannedEndUtc { get; init; }

    public DateTimeOffset EndedUtc { get; init; }

    public decimal AppliedValue { get; init; }

    public decimal ReturnValue { get; init; }

    // One of AdjustmentHow.
    public string How { get; init; } = string.Empty;

    public decimal? AveragePrice { get; init; }

    public decimal? DayAveragePrice { get; init; }

    public string? Unit { get; init; }

    public LowestGuardReading? LowestGuard { get; init; }

    public decimal? GuardBelow { get; init; }
}
