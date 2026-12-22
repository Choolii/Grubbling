using Grubbling.Executor;

namespace Grubbling.Planner;

// What the planner decided for one window: the line the user reads, the blocks in which the device runs, when the
// planner should look again if it is waiting for prices, and the facts the plan log shows under the plan.
public sealed record WindowChoice(string Line, List<PlannedBlock> Blocks, DateTimeOffset? RetryAtUtc, List<LogDetail> Details);
