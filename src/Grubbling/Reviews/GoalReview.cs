namespace Grubbling.Reviews;

// One goal deadline of the day, as it was checked (see GoalCheck). Name is the device's name when Home Assistant knows it.
public sealed record GoalReview
{
    public string InstructionId { get; init; } = string.Empty;

    public string EntityId { get; init; } = string.Empty;

    public string? Name { get; init; }

    public bool Met { get; init; }

    public decimal RanHours { get; init; }

    public decimal NeededHours { get; init; }

    public bool OneRun { get; init; }

    // Only read for a OneRun goal, where it says how long the one run was. Zero when the device did not run.
    public decimal LongestRunHours { get; init; }

    public decimal? Cost { get; init; }

    public decimal? AveragePrice { get; init; }

    public decimal? BestAveragePrice { get; init; }

    public decimal? WindowAveragePrice { get; init; }

    public decimal? Saved { get; init; }

    public string? Unit { get; init; }

    public bool Overridden { get; init; }

    public int Failures { get; init; }

    public bool DryRun { get; init; }
}
