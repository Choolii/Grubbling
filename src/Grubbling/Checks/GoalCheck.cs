namespace Grubbling.Checks;

// What really happened for one goal deadline, written down after the deadline passed. Stored in goal-checks.json.
// Prices are null when the prices of that time are not known, so nothing shows a guessed average.
public sealed record GoalCheck
{
    public string InstructionId { get; init; } = string.Empty;

    public string EntityId { get; init; } = string.Empty;

    public DateTimeOffset DeadlineUtc { get; init; }

    public DateTimeOffset WindowStartUtc { get; init; }

    public decimal NeededHours { get; init; }

    // Hours the device was really on in the window, from Home Assistant's history.
    public decimal RanHours { get; init; }

    // True when the device ran long enough. See GoalCheckMaker.Tolerance for the small allowance. A OneRun goal is met
    // only by one unbroken run of NeededHours (see LongestRunHours).
    public bool Met { get; init; }

    // True for a goal that must run in one go (Goal.OneRun), so the card reads its runs that way.
    public bool OneRun { get; init; }

    // The longest unbroken run in the window, in hours. Zero when the device did not run.
    public decimal LongestRunHours { get; init; }

    // How many separate runs the device had in the window. More than one means the run was split.
    public int RunCount { get; init; }

    // The average price over the time the device ran. Null when the prices for that time are unknown.
    public decimal? AveragePrice { get; init; }

    // The average price of the cheapest NeededHours in the window, as the planner would pick them. Null when unknown.
    public decimal? BestAveragePrice { get; init; }

    // The time-weighted average price of the whole window, which is what running at an average time in it costs. Null
    // when the window has gaps in its prices.
    public decimal? WindowAveragePrice { get; init; }

    // True when the solar forecast changed a price in the window. The prices, the cost and the saving then count own sun at
    // what it could have been sold for.
    public bool CountsSun { get; init; }

    // The price unit, such as SEK/kWh. Null when the price sensor does not name one.
    public string? Unit { get; init; }

    // What the run cost: hours run, times the device's PowerKw, times the average price. Null when the device had no draw
    // at the time of the check, when the run has no average price, or when the unit is not per kWh (see RunCost).
    public decimal? Cost { get; init; }

    // What the run saved against running at an average time in the window (see RunSaving). Null when any part is unknown.
    public decimal? Saved { get; init; }

    // Dry run switches nothing, so the device's history was not Grubbling's work. The user must read the check that way.
    public bool DryRun { get; init; }

    // How many "failed" log entries for this goal fell inside the window.
    public int Failures { get; init; }

    // True when the user changed the device by hand inside the window, so Grubbling backed off.
    public bool Overridden { get; init; }

    public DateTimeOffset CheckedUtc { get; init; }
}
