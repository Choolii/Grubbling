using Grubbling.Executor;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;
using Grubbling.Rules;

namespace Grubbling.Planner;

// Plans one active goal. For each deadline in the next two days it decides when the device runs (WindowDecision),
// writes the timed actions to the plan queue, and keeps one line per deadline for the user. The planner never calls
// the device itself: the executor does that, with its own checks.
// Transient: it holds the typed HTTP client, so the caller's scope creates it.
public sealed class GoalPlanner(
    DeviceLookup devices,
    HomeClock clock,
    HomeAssistantClient homeAssistant,
    PlanQueue queue,
    InstructionStore instructions,
    ActionLog log,
    TimeProvider timeProvider,
    ILogger<GoalPlanner> logger)
{
    // Two days ahead covers tomorrow's deadline, which is the one whose prices may not be out yet.
    public static readonly TimeSpan Horizon = TimeSpan.FromHours(48);

    // A device that is missing from Home Assistant is looked at again after this long. Until then nothing is planned.
    public static readonly TimeSpan MissingDeviceRetry = TimeSpan.FromHours(1);

    // Returns null when nothing is planned: no home zone has been read yet, no goal device, or the goal was paused,
    // deleted or edited while it was being planned. prices is the list read once for this pass. Null means no sensor.
    // previous is the plan made before this one, so a OneRun run that is under way can be kept as it is.
    // power keeps the goal apart from the others under the power limit. Null when the device's draw is not known.
    public async Task<GoalPlan?> PlanAsync(
        Instruction instruction,
        PriceList? prices,
        GoalPlan? previous = null,
        PlanPower? power = null,
        CancellationToken ct = default)
    {
        var goal = instruction.Goal;
        var entityId = goal?.EntityId;
        if (goal is null || string.IsNullOrWhiteSpace(entityId))
        {
            return null;
        }

        var zone = await clock.TryZoneAsync(ct);
        if (zone is null)
        {
            return null;
        }

        var nowUtc = timeProvider.GetUtcNow();
        var device = await devices.FindStateAsync(entityId, ct);
        if (device is null)
        {
            return await NotInHomeAsync(instruction, entityId, zone, nowUtc, ct);
        }

        // A run that is under way is kept as it is, even when it crosses a deadline. Nothing else is planned until it ends,
        // so no new block overlaps it.
        var kept = LockedRun.Find(goal, device, previous, nowUtc);
        var planFrom = kept is { } under ? Times.Later(nowUtc, under.EndUtc) : nowUtc;
        var context = new PlanContext(HomeOverview.ResolveName(device), zone, planFrom, prices, goal.OneRun, power);
        var lines = new List<string>();
        var blocks = new List<PlannedBlock>();
        var details = new List<LogDetail>();
        DateTimeOffset? retryAt = null;
        var keptPlaced = false;

        foreach (var window in GoalWindows.Build(goal, nowUtc, zone, Horizon))
        {
            // The deadline this run was started for. The run needs nothing more, so the window gets no new block.
            if (kept is { } run && StartsIn(run, window))
            {
                AddKept(run, context.Name, zone, lines, blocks);
                keptPlaced = true;
                continue;
            }

            var need = await NeedAsync(instruction.Id, goal, window, entityId, nowUtc, ct);
            var choice = WindowDecision.Decide(window, need, context);

            lines.Add(choice.Line);
            blocks.AddRange(choice.Blocks);
            details.AddRange(choice.Details);
            retryAt = Earlier(retryAt, choice.RetryAtUtc);
        }

        // A run started for a deadline that has already passed is still under way, so it is kept, and first in the lines.
        if (kept is { } orphan && !keptPlaced)
        {
            var keptLines = new List<string>();
            AddKept(orphan, context.Name, zone, keptLines, blocks);
            lines.InsertRange(0, keptLines);
        }

        // Read as late as possible, so the turn_off decision uses the device as it is right now. A OneRun device is never
        // turned off unless one of its planned blocks ends. An appliance ends its own program, and cutting it short can
        // leave dirty water in it, so a device that is on outside any block is left alone.
        var deviceIsOn = !goal.OneRun && OnTime.IsOn(await devices.FindStateAsync(entityId, ct));
        var domain = entityId.Split('.')[0];
        var actions = PlanActions.Build(instruction.Id, entityId, domain, blocks, deviceIsOn, nowUtc);
        if (instruction.PreviewOnly)
        {
            actions = actions.Select(action => action with { PreviewOnly = true }).ToList();
        }

        await queue.ReplaceForInstructionAsync(instruction.Id, actions, ct);

        // The goal may have stopped or changed while this plan was made. Nothing would remove these actions later,
        // so they are removed now.
        if (!await IsStillPlannedAsync(instruction, ct))
        {
            await queue.RemoveForInstructionAsync(instruction.Id, ct);
            return null;
        }

        return new GoalPlan
        {
            InstructionId = instruction.Id,
            PreviewOnly = instruction.PreviewOnly,
            PlannedAtUtc = nowUtc,
            Summary = PlanText.Summary(context.Name, actions, zone),
            Lines = lines,
            RetryAtUtc = retryAt,
            Actions = actions,
            Blocks = blocks,
            Details = details,
            HadPrices = prices is { Slots.Count: > 0 }
        };
    }

    // A device that is not in Home Assistant cannot be switched, so no action is kept for it. The user is told why.
    async Task<GoalPlan> NotInHomeAsync(Instruction instruction, string entityId, TimeZoneInfo zone, DateTimeOffset nowUtc, CancellationToken ct)
    {
        await queue.RemoveForInstructionAsync(instruction.Id, ct);

        return new GoalPlan
        {
            InstructionId = instruction.Id,
            PreviewOnly = instruction.PreviewOnly,
            PlannedAtUtc = nowUtc,
            Summary = PlanText.Summary(entityId, [], zone),
            Lines = [$"{entityId} is not in Home Assistant, so nothing is planned."],
            RetryAtUtc = nowUtc + MissingDeviceRetry,
            Actions = []
        };
    }

    // The goal is still planned when it is still active and still the version that was planned.
    async Task<bool> IsStillPlannedAsync(Instruction planned, CancellationToken ct)
    {
        var stored = await instructions.GetAsync(planned.Id, ct);
        return stored is { Status: InstructionStatus.Active } && stored.Version == planned.Version;
    }

    // How much of the goal's run is still to do before this window's deadline. A OneRun goal needs its whole run again
    // unless one unbroken run already reached it, because a program that was split did not run in one go.
    async Task<TimeSpan> NeedAsync(string instructionId, Goal goal, GoalWindow window, string entityId, DateTimeOffset nowUtc, CancellationToken ct)
    {
        var total = TimeSpan.FromHours((double)goal.RunHours);
        var runs = await RunsSinceAsync(instructionId, entityId, window, nowUtc, ct);

        if (goal.OneRun)
        {
            return WholeRun.Done(runs, total) ? TimeSpan.Zero : total;
        }

        return total - Total(runs);
    }

    // Only a window that has started can have run already, so only its runs are looked up. Each run is the stretch the
    // device was on inside the window, oldest first.
    async Task<List<TimeBlock>> RunsSinceAsync(string instructionId, string entityId, GoalWindow window, DateTimeOffset nowUtc, CancellationToken ct)
    {
        if (window.StartUtc >= nowUtc)
        {
            return [];
        }

        var history = await TryHistoryAsync(entityId, window, nowUtc, ct);
        if (history is { Count: > 0 })
        {
            return OnTime.RunningBlocks(history, window.StartUtc, nowUtc);
        }

        // Home Assistant has no history for this span, so the action log is the record of what Grubbling ran.
        var entries = await log.ListAsync(ActionLog.MaxEntries, ct);
        return LoggedRunTime.Runs(entries, instructionId, entityId, window.StartUtc, nowUtc);
    }

    static TimeSpan Total(List<TimeBlock> runs)
    {
        return TimeSpan.FromTicks(runs.Sum(run => WholeRun.Length(run).Ticks));
    }

    // A failed history read is logged and then treated as no history, so the planner counts from its own log instead.
    async Task<List<EntityState>?> TryHistoryAsync(string entityId, GoalWindow window, DateTimeOffset nowUtc, CancellationToken ct)
    {
        try
        {
            return await homeAssistant.GetHistoryAsync(entityId, window.StartUtc, nowUtc, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not read the history of {EntityId}. Counting its runs from the action log instead.", entityId);
            return null;
        }
    }

    // The run is the line and the block of the deadline it was started for. The user reads the line in the plan.
    static void AddKept(TimeBlock run, string name, TimeZoneInfo zone, List<string> lines, List<PlannedBlock> blocks)
    {
        var line = PlanText.Locked(name, PlanText.DayAndTime(run.EndUtc, zone));
        lines.Add(line);
        blocks.Add(new PlannedBlock(run.StartUtc, run.EndUtc, line));
    }

    // A run belongs to the window it starts in.
    static bool StartsIn(TimeBlock run, GoalWindow window)
    {
        return run.StartUtc >= window.StartUtc && run.StartUtc < window.DeadlineUtc;
    }

    static DateTimeOffset? Earlier(DateTimeOffset? first, DateTimeOffset? second)
    {
        if (first is null)
        {
            return second;
        }

        if (second is null)
        {
            return first;
        }

        return Times.Earlier(first.Value, second.Value);
    }
}
