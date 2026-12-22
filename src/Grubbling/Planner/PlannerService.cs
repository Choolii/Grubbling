using System.Globalization;
using Grubbling.Agents;
using Grubbling.Attention;
using Grubbling.Checks;
using Grubbling.DayPlans;
using Grubbling.Disk;
using Grubbling.Outlook;
using Grubbling.Economy;
using Grubbling.Executor;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;
using Grubbling.Prices;
using Grubbling.Reviews;
using Grubbling.Rules;
using Grubbling.Settings;
using Grubbling.Solar;

namespace Grubbling.Planner;

// Plans the active goals in the background. A goal is planned again when its instruction changes, when the prices
// change (tomorrow's come around 13:15), at midnight, when a manual override starts or ends, when a device is left on
// without a turn_off that was asked for in the last 15 minutes, and when the planner was waiting for prices and that
// wait is over.
public sealed class PlannerService(
    IServiceScopeFactory scopes,
    PlannerStatus status,
    GrubblingSettings settings,
    TimeProvider timeProvider,
    ILogger<PlannerService> logger) : BackgroundService
{
    // A new price or an override is picked up within this time.
    public static readonly TimeSpan CheckInterval = TimeSpan.FromMinutes(1);

    // How long Grubbling waits before it asks for a turn_off again. A turn_off that a real device missed, such as a
    // Zigbee or Tuya hiccup, must still be retried. Asking on every pass would fill the log, so it is asked for at
    // most four times an hour.
    static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!settings.ExecutorEnabled)
        {
            logger.LogInformation("The planner is turned off by Grubbling:ExecutorEnabled, so no goals are planned.");
            return;
        }

        try
        {
            await RunPassesAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Stopping the host is not an error.
        }
    }

    // The first pass runs at once, so every goal has a plan after a start. A failed pass is logged by SafeRun, and the
    // loop carries on with the next pass, so one bad pass never stops the planner.
    async Task RunPassesAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(CheckInterval, timeProvider);
        do
        {
            await SafeRun.RunAsync(() => PlanDueAsync(ct), logger, LogLevel.Error, ct,
                "The planner pass failed. It runs again in a minute.");
        }
        while (await timer.WaitForNextTickAsync(ct));
    }

    // One pass over the active goals. Internal so the tests can run a pass without the timer. It does not check
    // ExecutorEnabled: the background loop does that, and the tests call this directly.
    internal async Task PlanDueAsync(CancellationToken ct = default)
    {
        // Without a Home Assistant address there is no zone and no price, so there is nothing to plan yet.
        if (string.IsNullOrWhiteSpace(settings.HomeAssistantUrl))
        {
            return;
        }

        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;

        var goals = await ActiveGoalsAsync(services, ct);
        status.KeepOnly(goals.Select(goal => goal.Id));

        var zone = await services.GetRequiredService<HomeClock>().TryZoneAsync(ct);
        if (zone is null)
        {
            return;
        }

        var nowUtc = timeProvider.GetUtcNow();
        var today = TimeZoneInfo.ConvertTime(nowUtc, zone).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        // The prices are read once, so every goal in this pass is planned from the same numbers.
        var prices = await services.GetRequiredService<PriceSource>().ReadAsync(ct);
        var fingerprint = PriceFingerprint.Of(prices);
        var queued = await services.GetRequiredService<PlanQueue>().ListAsync(ct);
        var home = await services.GetRequiredService<HomeStore>().LoadAsync(ct);

        var solar = await services.GetRequiredService<SolarForecasts>().PlanAsync(home.Energy, ct);

        // The day plan made on an earlier pass. A new one changes the key, so the goals keep clear of it on the next pass.
        var dayPlan = await services.GetRequiredService<DayPlanStore>().LoadAsync(ct);
        var activeAdjustments = await ActiveAdjustmentsAsync(services, ct);

        // Every goal that is due is found first. A goal planned early in the pass must know which other plans are about to
        // be replaced, so it does not keep clear of runs that will not happen (see PlannedLoads).
        var due = new List<DueGoal>();
        foreach (var instruction in goals)
        {
            var overridden = await IsOverriddenAsync(instruction, services, nowUtc, ct);
            var previous = status.Get(instruction.Id);
            if (previous is not null && previous.PreviewOnly != instruction.PreviewOnly)
            {
                previous = null;
            }
            var facts = new PlanFacts(
                PricesLost: prices is { Slots.Count: 0 },
                TurnOffMissing: await TurnOffMissingAsync(instruction, queued, previous, overridden, nowUtc, services, ct),
                NowUtc: nowUtc);

            var dayPlanLoads = DayPlanLoads.Of(dayPlan, activeAdjustments, home, instruction.Goal?.EntityId);
            var key = PlanKey(instruction, fingerprint, today, overridden, home, solar, dayPlanLoads);
            if (PlanDue.Decide(previous, status.KeyOf(instruction.Id), key, facts))
            {
                due.Add(new DueGoal(instruction, key, previous, dayPlanLoads));
            }
        }

        var waiting = due.Select(goal => goal.Instruction.Id).ToHashSet();
        foreach (var goal in due)
        {
            waiting.Remove(goal.Instruction.Id);
            var power = PlannedLoads.PowerOf(goal.Instruction, goals, waiting, status, home, solar, goal.DayPlanLoads, nowUtc);
            await SafeRun.RunAsync(() => PlanOneAsync(goal, prices, power, services, ct), logger, LogLevel.Error, ct,
                "Could not plan the goal of instruction {InstructionId}.", goal.Instruction.Id);
        }

        // The look at the coming days comes just before the day plan, so a new look is read by a plan made on this pass.
        var daysAhead = services.GetRequiredService<DaysAheadRunner>();
        await SafeRun.RunAsync(() => daysAhead.RunDueAsync(zone, prices, ct), logger, LogLevel.Error, ct,
            "Looking at the coming days failed. It is tried again in a minute.");

        // The day plan comes after the goals, and reads the prices this pass already has. It makes no change itself.
        var dayPlans = services.GetRequiredService<DayPlanRunner>();
        await SafeRun.RunAsync(() => dayPlans.RunDueAsync(zone, prices, ct), logger, LogLevel.Error, ct,
            "The day plan failed. It is tried again in a minute.");

        // The adjustments follow the day plan, so a plan made on this pass is carried out on this pass.
        var adjustments = services.GetRequiredService<AdjustmentRunner>();
        await SafeRun.RunAsync(() => adjustments.RunAsync(zone, prices?.Unit, ct), logger, LogLevel.Error, ct,
            "The adjustments failed. They are checked again in a minute.");

        var switcher = services.GetRequiredService<RunSwitcher>();
        await SafeRun.RunAsync(() => switcher.RunAsync(ct), logger, LogLevel.Error, ct,
            "The runs failed. They are checked again in a minute.");

        var expensiveSwitches = services.GetRequiredService<ExpensiveSwitcher>();
        await SafeRun.RunAsync(() => expensiveSwitches.RunAsync(ct), logger, LogLevel.Error, ct,
            "The switches that are on when it is expensive failed. They are checked again in a minute.");

        // The quota switches follow the same steps, and turn on by themselves when a period would end short.
        var quotaSwitches = services.GetRequiredService<QuotaSwitcher>();
        await SafeRun.RunAsync(() => quotaSwitches.RunAsync(zone, ct), logger, LogLevel.Error, ct,
            "The quota switches failed. They are checked again in a minute.");

        // The checks come last, so a check that fails or waits on Home Assistant never delays a plan. Only the checks
        // read the price history, so a broken history file stops the checks and nothing else.
        await SafeRun.RunAsync(() => KeepPricesAsync(prices, services, ct), logger, LogLevel.Error, ct,
            "Could not update the price history. It is tried again in a minute.");

        var checks = services.GetRequiredService<GoalCheckRunner>();
        await SafeRun.RunAsync(() => checks.CheckDueAsync(zone, prices?.Unit, ct), logger, LogLevel.Error, ct,
            "The goal checks failed. They run again in a minute.");

        // The price self-healing comes before the daily review. Both may call the AI, which can be slow, so they never hold up
        // a plan or a check. The review is last, and it is made once a day, after 01:00.
        if (prices is not null)
        {
            var healer = services.GetRequiredService<PriceSelfHealer>();
            await SafeRun.RunAsync(() => healer.CheckAsync(prices, ct), logger, LogLevel.Error, ct,
                "Could not check the price reading. It is checked again in a minute.");
        }

        // Yesterday's energy of the metered devices, for the Economy tab. Once a day, after 01:00. It only reads.
        var energy = services.GetRequiredService<EnergyDayRunner>();
        await SafeRun.RunAsync(() => energy.RunDueAsync(zone, prices?.Unit, ct), logger, LogLevel.Error, ct,
            "Could not write yesterday's energy. It is tried again in a minute.");

        // The disk and the recorder are read once a day, for the trend on the storage page. The check is cheap on every other pass.
        var storage = services.GetRequiredService<StorageDaily>();
        await SafeRun.RunAsync(() => storage.RecordDueAsync(zone, ct), logger, LogLevel.Error, ct,
            "Could not save today's storage reading. It is tried again in a minute.");

        var reviews = services.GetRequiredService<DayReviewRunner>();
        await SafeRun.RunAsync(() => reviews.RunDueAsync(zone, ct), logger, LogLevel.Error, ct,
            "The daily review failed. It is tried again in a minute.");

        // The agents come after the review. A run may take two minutes, so the schedule only queues them here, and the worker runs them.
        // The prices are passed on for the "New prices came" event, which does not wait for the day plan.
        var agents = services.GetRequiredService<AgentScheduler>();
        await SafeRun.RunAsync(() => agents.RunDueAsync(zone, prices, ct), logger, LogLevel.Error, ct,
            "The agent schedule failed. It is checked again in a minute.");

        // Last, so it also tells about the problems of this pass.
        var problems = services.GetRequiredService<ProblemNotifier>();
        await SafeRun.RunAsync(() => problems.RunAsync(ct), logger, LogLevel.Error, ct,
            "Could not notify about problems. It is checked again in a minute.");
    }

    // The goal checks look back two days, so the prices are kept as they come in (see PriceHistory).
    static async Task KeepPricesAsync(PriceList? prices, IServiceProvider services, CancellationToken ct)
    {
        if (prices is not null)
        {
            await services.GetRequiredService<PriceHistory>().MergeAsync(prices.Slots, prices.Unit, ct);
        }
    }

    static async Task<List<Instruction>> ActiveGoalsAsync(IServiceProvider services, CancellationToken ct)
    {
        var all = await services.GetRequiredService<InstructionStore>().ListAsync(ct);
        return all
            .Where(instruction => instruction.Status == InstructionStatus.Active && instruction.Goal is not null)
            .ToList();
    }

    static async Task<List<Instruction>> ActiveAdjustmentsAsync(IServiceProvider services, CancellationToken ct)
    {
        var all = await services.GetRequiredService<InstructionStore>().ListAsync(ct);
        return ActiveAdjustments.Of(all);
    }

    // A goal without a device has nothing to be overridden.
    static async Task<bool> IsOverriddenAsync(Instruction instruction, IServiceProvider services, DateTimeOffset nowUtc, CancellationToken ct)
    {
        var entityId = instruction.Goal?.EntityId;
        if (entityId is null)
        {
            return false;
        }

        return await services.GetRequiredService<OverrideTracker>().IsOverriddenAsync(entityId, nowUtc, ct);
    }

    // A device that is on, with no turn_off queued for its goal, would stay on after its run. An overridden device is
    // the user's, and the executor would skip that turn_off anyway, so it does not count. A OneRun device is never
    // missing one: an appliance ends its own program, and a turn_off asked for here would cut it short.
    static async Task<bool> TurnOffMissingAsync(
        Instruction instruction,
        List<PlannedAction> queued,
        GoalPlan? previous,
        bool overridden,
        DateTimeOffset nowUtc,
        IServiceProvider services,
        CancellationToken ct)
    {
        var entityId = instruction.Goal?.EntityId;
        if (entityId is null || overridden || instruction.Goal?.OneRun == true)
        {
            return false;
        }

        var state = await services.GetRequiredService<DeviceLookup>().FindStateAsync(entityId, ct);
        if (state is null || !OnTime.IsOn(state))
        {
            return false;
        }

        // A due turn_off counts too. The executor has not taken it yet, and a replan would drop it.
        var hasTurnOff = queued.Any(action =>
            action.InstructionId == instruction.Id
            && action.Service.EndsWith(".turn_off", StringComparison.Ordinal));
        if (hasTurnOff)
        {
            return false;
        }

        return !AskedAndUnchanged(previous, state, nowUtc);
    }

    // True while Grubbling's last turn_off is already due, the device has not changed since it was due, and the retry
    // time has not come yet. A turn_off that was taken but did not switch the device off, such as one run in dry run,
    // would otherwise be asked for again on every pass and fill the log. So Grubbling asks again only after RetryAfter.
    // A device that changed after the turn_off was due is missing at once, and a new plan asks again right away.
    static bool AskedAndUnchanged(GoalPlan? previous, EntityState state, DateTimeOffset nowUtc)
    {
        var due = LastDueTurnOff(previous, nowUtc);
        if (due is null)
        {
            return false;
        }

        // Without last_changed the planner cannot tell whether the device changed, so it asks again, as before.
        if (state.LastChanged == default)
        {
            return false;
        }

        return state.LastChanged <= due.AtUtc && nowUtc < due.AtUtc + RetryAfter;
    }

    // The latest turn_off of the last plan that is already due, or null when there is none.
    static PlannedAction? LastDueTurnOff(GoalPlan? previous, DateTimeOffset nowUtc)
    {
        if (previous is null)
        {
            return null;
        }

        return previous.Actions
            .Where(action => action.Service.EndsWith(".turn_off", StringComparison.Ordinal) && action.AtUtc <= nowUtc)
            .MaxBy(action => action.AtUtc);
    }

    // The plan is made again when any part of the key changes. The version covers edits and re-activation, the prices
    // cover new prices, the date covers midnight, and the override covers a manual change starting or ending. The rest
    // covers a new power limit, a new draw for the device, a new solar forecast or setting, and what the day plan draws.
    static string PlanKey(
        Instruction instruction,
        string fingerprint,
        string today,
        bool overridden,
        HomeData home,
        SolarPlan? solar,
        List<PlannedLoad> dayPlanLoads)
    {
        var deviceKw = PlannedLoads.KwOf(instruction.Goal?.EntityId, home);
        return $"{instruction.Version}|{fingerprint}|{today}|{overridden}|{home.Energy.MaxPowerKw}|{deviceKw}|{SolarKey(solar)}|{string.Join(",", dayPlanLoads)}";
    }

    static string SolarKey(SolarPlan? solar)
    {
        if (solar is null)
        {
            return "no-solar";
        }

        var hash = new HashCode();
        foreach (var hour in solar.Hours)
        {
            hash.Add(hour);
        }

        return $"{solar.HomeUseKw}/{solar.SellPrice}/{hash.ToHashCode()}";
    }

    // The key is remembered only after a plan was made, so a goal that failed to plan is tried again on the next pass.
    async Task PlanOneAsync(DueGoal goal, PriceList? prices, PlanPower? power, IServiceProvider services, CancellationToken ct)
    {
        var instruction = goal.Instruction;
        var plan = await services.GetRequiredService<GoalPlanner>().PlanAsync(instruction, prices, goal.Previous, power, ct);
        if (plan is null)
        {
            return;
        }

        // Without prices there is nothing to say about the sun, so what is known is kept.
        if (prices is { Slots.Count: > 0 })
        {
            await services.GetRequiredService<SunnyPrices>().SavePlanAsync(instruction.Id, prices, power, ct);
        }

        status.Remember(plan, goal.Key);

        var entry = new LogEntry
        {
            TimeUtc = plan.PlannedAtUtc,
            Kind = LogKinds.Plan,
            InstructionId = instruction.Id,
            EntityId = instruction.Goal?.EntityId,
            Message = plan.Summary,
            Details = plan.Details,
            Blocks = plan.Blocks.Select(block => new LogBlock(block.StartUtc, block.EndUtc)).ToList()
        };

        // A plan the same as the newest one of this goal is not written again (see ActionLog.AddPlanAsync).
        await services.GetRequiredService<ActionLog>().AddPlanAsync(entry, ct);
    }

    // A goal to plan on this pass, the key its plan is made under, the plan it has now, and what the day plan draws.
    sealed record DueGoal(Instruction Instruction, string Key, GoalPlan? Previous, List<PlannedLoad> DayPlanLoads);
}
