using Grubbling.Executor;
using Grubbling.HomeAssistant;
using Grubbling.Planner;

namespace Grubbling.Checks;

// Everything one check is made from. The runner gathers it, and GoalCheckMaker turns it into a GoalCheck.
// Times are UTC. Prices are empty when none are known for the window.
public sealed record GoalCheckFacts(
    string InstructionId,
    string EntityId,
    decimal NeededHours,
    bool OneRun,
    GoalWindow Window,
    List<EntityState> History,
    List<PriceSlot> Prices,
    bool CountsSun,
    string? Unit,
    decimal? PowerKw,
    List<LogEntry> Entries,
    bool DryRun,
    DateTimeOffset CheckedUtc);
