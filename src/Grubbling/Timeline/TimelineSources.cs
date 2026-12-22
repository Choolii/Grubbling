using Grubbling.Agents;
using Grubbling.Checks;
using Grubbling.DayPlans;
using Grubbling.Executor;
using Grubbling.Reviews;
using Grubbling.Rules;
using Grubbling.Switches;

namespace Grubbling.Timeline;

// Everything a day's timeline is built from. The reader fills it from the stores, and the tests pass it in directly.
// DeviceNames holds the name of each device, or null when Home Assistant does not know it.
// AgentRuns holds the runs of every agent. The builder keeps the finished ones that were not tests.
public sealed record TimelineSources(
    List<LogEntry> Entries,
    List<GoalCheck> Checks,
    List<RuleRun> Runs,
    List<DeviceSwitch> Switches,
    List<Instruction> Instructions,
    DayReview? Review,
    Dictionary<string, string?> DeviceNames,
    List<AdjustmentCheck> AdjustmentChecks,
    List<AgentRun> AgentRuns);
