using Grubbling.Executor;

namespace Grubbling.Planner;

// The result of planning one goal. Lines has one line per deadline, for the user. RetryAtUtc is the time the planner
// looks at the goal again even when nothing changed, because it was waiting for prices.
public sealed record GoalPlan
{
    public string InstructionId { get; init; } = string.Empty;

    public bool PreviewOnly { get; init; }

    public DateTimeOffset PlannedAtUtc { get; init; }

    // One sentence for the log, such as "Planned Water heater: 2 runs, next at 02:00."
    public string Summary { get; init; } = string.Empty;

    public List<string> Lines { get; init; } = [];

    public DateTimeOffset? RetryAtUtc { get; init; }

    // True when the plan was made from a non-empty price list. A plan made without prices has nothing to protect.
    public bool HadPrices { get; init; }

    public List<PlannedAction> Actions { get; init; } = [];

    // The running blocks the plan chose, one or none per deadline. A OneRun run that is under way is found here, so a
    // replan keeps it (see LockedRun). The blocks are the ones the plan made, not the actions that are still to come.
    public List<PlannedBlock> Blocks { get; init; } = [];

    // The facts behind the lines, for each deadline in order (see WindowFacts). The plan log shows them under the plan.
    public List<LogDetail> Details { get; init; } = [];
}
