using System.Globalization;
using Microsoft.Extensions.Logging;
using Grubbling.Agents;
using Grubbling.Executor;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;
using Grubbling.Planner;
using Grubbling.Rules;
using Grubbling.Settings;
using Grubbling.Solar;

namespace Grubbling.Checks;

// Checks each goal deadline once, after it has passed, against what Home Assistant says the device really did.
// It runs at the end of every planner pass, so no separate timer is needed.
// Transient: it holds the typed HTTP client, so the caller's scope creates it.
public sealed class GoalCheckRunner(
    InstructionStore instructions,
    HomeAssistantClient homeAssistant,
    ActionLog log,
    GoalCheckStore checks,
    PriceHistory prices,
    SunnyPrices sunnyPrices,
    HomeStore homes,
    HistoryWarnings warnings,
    GrubblingSettings settings,
    AgentEvents events,
    TimeProvider timeProvider,
    ILogger<GoalCheckRunner> logger)
{
    // A deadline older than this is not checked. A pass runs every minute, so each deadline is seen many times before it is too old.
    static readonly TimeSpan Lookback = TimeSpan.FromHours(48);

    // Home Assistant records a change a moment after it happens, so a deadline is checked only this long after it passed.
    static readonly TimeSpan SettleTime = TimeSpan.FromMinutes(5);

    // A slow Home Assistant must not hold up the next planner pass for long. A read that takes longer is given up,
    // and the deadline is tried again on the next pass.
    static readonly TimeSpan HistoryTimeout = TimeSpan.FromSeconds(20);

    public async Task CheckDueAsync(TimeZoneInfo zone, string? unit, CancellationToken ct)
    {
        warnings.ForgetBefore(timeProvider.GetUtcNow() - Lookback);

        // The file is read once for the whole pass. Each goal takes its own checks from this copy.
        var written = await checks.LoadAllAsync(ct);

        var active = (await instructions.ListAsync(ct))
            .Where(instruction => instruction.Status == InstructionStatus.Active && instruction.Goal is not null);

        foreach (var instruction in active)
        {
            await SafeRun.RunAsync(() => CheckGoalAsync(instruction, written, zone, unit, ct), logger, LogLevel.Error, ct,
                "Could not check the goal of instruction {InstructionId}.", instruction.Id);
        }
    }

    async Task CheckGoalAsync(Instruction instruction, List<GoalCheck> written, TimeZoneInfo zone, string? unit, CancellationToken ct)
    {
        var goal = instruction.Goal;
        var entityId = goal?.EntityId;
        if (goal is null || entityId is null)
        {
            return;
        }

        var nowUtc = timeProvider.GetUtcNow();
        var done = written
            .Where(check => check.InstructionId == instruction.Id)
            .Select(check => check.DeadlineUtc)
            .ToHashSet();

        var due = DueWindows(goal, ActivationOf(instruction), nowUtc, zone, done);
        if (due.Count == 0)
        {
            return;
        }

        // The log, the prices and the device's draw are read once for all the deadlines of this goal.
        var entries = await log.ListAsync(ActionLog.MaxEntries, ct);
        var grid = await prices.ListAsync(unit, ct);
        var slots = await sunnyPrices.PutOnAsync(grid, instruction.Id, unit, ct);
        var powerKw = await PowerKwAsync(entityId, ct);

        foreach (var window in due)
        {
            var history = await TryHistoryAsync(instruction.Id, entityId, window, ct);
            if (history is null)
            {
                continue;
            }

            var facts = new GoalCheckFacts(
                instruction.Id,
                entityId,
                goal.RunHours,
                goal.OneRun,
                window,
                history,
                slots,
                CountsSun(window, grid, slots),
                unit,
                powerKw,
                entries,
                settings.DryRun || instruction.PreviewOnly,
                timeProvider.GetUtcNow());

            var check = GoalCheckMaker.Make(facts);
            await checks.AddAsync(check, ct);
            if (!check.Met && !instruction.PreviewOnly)
            {
                PublishMissed(instruction, check, zone);
            }
        }
    }

    static bool CountsSun(GoalWindow window, List<PriceSlot> grid, List<PriceSlot> slots)
    {
        return slots.Except(grid).Any(slot => slot.StartUtc < window.DeadlineUtc && slot.EndUtc > window.StartUtc);
    }

    // The agents that wait for a goal that was not met. The deadline is shown in the zone the home keeps its times in.
    void PublishMissed(Instruction instruction, GoalCheck check, TimeZoneInfo zone)
    {
        var time = TimeZoneInfo.ConvertTime(check.DeadlineUtc, zone).ToString("HH:mm", CultureInfo.InvariantCulture);
        var title = instruction.Summary ?? instruction.Text;
        events.Publish(GrubblingEventKinds.GoalMissed, $"{title}: deadline {time} missed, ran {check.RanHours} of {check.NeededHours} hours");
    }

    // The time the goal was switched on. A goal switched on before ActivatedUtc was kept has none, so its last save
    // stands in. Activating sets UpdatedUtc, and every later save only moves it later. That skips some deadlines, but it
    // never invents a miss, because no window starts before the goal was really running.
    internal static DateTimeOffset? ActivationOf(Instruction instruction)
    {
        if (instruction.ActivatedUtc is { } activated)
        {
            return activated;
        }

        return instruction.Status == InstructionStatus.Active ? instruction.UpdatedUtc : null;
    }

    // The deadlines this pass checks: inside the lookback, past the settle time, not checked yet, and seen by the goal.
    // Without an activation time there is no start to measure from, so nothing is checked.
    internal static List<GoalWindow> DueWindows(
        Goal goal,
        DateTimeOffset? activatedUtc,
        DateTimeOffset nowUtc,
        TimeZoneInfo zone,
        HashSet<DateTimeOffset> checkedDeadlines)
    {
        if (activatedUtc is not { } activated)
        {
            return [];
        }

        var windows = GoalWindows.Between(goal, nowUtc - Lookback, nowUtc - SettleTime, zone);
        return windows
            .Where(window => !checkedDeadlines.Contains(window.DeadlineUtc))
            .Where(window => SeenByGoal(window, activated, goal.RunHours))
            .ToList();
    }

    // A window that started after activation was seen by the goal. So was the first deadline after activation, when
    // there was still time for the whole run: a goal switched on at 19:00 for one hour by 22:00 is checked, but one
    // switched on at 21:55 could never make it, so that is no miss. The whole window is still checked, because the
    // planner also counts a run from before activation, and a check must not call that a miss.
    static bool SeenByGoal(GoalWindow window, DateTimeOffset activated, decimal runHours)
    {
        if (window.StartUtc >= activated)
        {
            return true;
        }

        var timeLeft = window.DeadlineUtc - activated;
        return timeLeft >= TimeSpan.FromHours((double)runHours);
    }

    // The draw the user set for the device, if any. It is kept on each check, so the cost is what the run cost at the time.
    async Task<decimal?> PowerKwAsync(string entityId, CancellationToken ct)
    {
        var home = await homes.LoadAsync(ct);
        return home.Devices.FirstOrDefault(device => device.EntityId == entityId)?.PowerKw;
    }

    // A history that cannot be read gives no check. Nothing is written, and the next pass tries this deadline again.
    // Each deadline is reported once (see HistoryWarnings), so a device without history does not fill the log.
    async Task<List<EntityState>?> TryHistoryAsync(string instructionId, string entityId, GoalWindow window, CancellationToken ct)
    {
        try
        {
            // The timeout is a token of its own, linked to the pass's token, so a timeout is an error here and not a stop.
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(HistoryTimeout);

            var history = await homeAssistant.GetHistoryAsync(entityId, window.StartUtc, window.DeadlineUtc, timeout.Token);
            if (history.Count > 0)
            {
                return history;
            }

            if (warnings.TryMark(instructionId, window.DeadlineUtc))
            {
                logger.LogWarning("Home Assistant has no history of {EntityId} from {FromUtc} to {ToUtc}, so the goal is not checked yet.",
                    entityId, window.StartUtc, window.DeadlineUtc);
            }

            return null;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // A repeat of the same failure on a later pass is not logged again. The first warning already says what failed.
            if (warnings.TryMark(instructionId, window.DeadlineUtc))
            {
                logger.LogWarning(ex, "Could not read the history of {EntityId}, so the goal is not checked yet.", entityId);
            }

            return null;
        }
    }
}
