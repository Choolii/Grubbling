namespace Grubbling.Reviews;

// What happened on one local day. The facts are made by code from what is already stored. The AI's note and suggestions
// come after, and are null when there is no AI or its answer could not be used. Stored in reviews.json.
public sealed record DayReview
{
    public DateOnly Day { get; init; }

    public List<GoalReview> Goals { get; init; } = [];

    public List<RuleReview> Rules { get; init; } = [];

    // The times the user changed each device by hand on this day. Only devices that were changed are listed.
    public Dictionary<string, int> ManualChanges { get; init; } = [];

    // Warnings and failures of the day, merged when the text is the same (see ReviewProblems).
    public List<ReviewProblem> Problems { get; init; } = [];

    // The runs of the day that stood out: longer than the device usually ran, or longer than its limit allows (see LongRuns).
    public List<DeviceLongRun> LongRuns { get; init; } = [];

    // How many times each limit turned a device off on the day, by the limit's instruction id. Only limits that did are listed.
    public Dictionary<string, int> LimitHits { get; init; } = [];

    // The lowerings of the day by the day plan, in the order they ended (see AdjustmentReviews).
    public List<AdjustmentReview> Adjustments { get; init; } = [];

    // One short line made by code, such as "4 of 4 goals met · 1 rule missed · 12.40 SEK saved · 1 problem".
    public string Score { get; init; } = string.Empty;

    public string? AiNote { get; init; }

    public List<ReviewSuggestion> AiSuggestions { get; init; } = [];

    public DateTimeOffset CreatedUtc { get; init; }
}
