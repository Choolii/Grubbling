using Grubbling.Checks;
using Grubbling.DayPlans;
using Grubbling.Executor;
using Grubbling.Rules;
using Grubbling.Switches;

namespace Grubbling.Reviews;

// Everything a day's review is made from. The builder reads it from the stores, and tests pass it in directly.
// DeviceNames holds the name of each device the review shows, or null when Home Assistant does not know it.
// AdjustmentChecks are the checks of the lowerings by the day plan, from which the day's lowerings are taken.
public sealed record ReviewSources(
    List<GoalCheck> Checks,
    List<RuleRun> Runs,
    List<LogEntry> Entries,
    List<Instruction> Instructions,
    List<DeviceSwitch> Switches,
    Dictionary<string, string?> DeviceNames,
    List<AdjustmentCheck> AdjustmentChecks);
