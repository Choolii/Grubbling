using System.Globalization;
using Grubbling.Executor;
using Grubbling.Heat;
using Grubbling.HomeModel;
using Grubbling.Outlook;
using Grubbling.Planner;
using Grubbling.Prices;
using Grubbling.Reviews;
using Grubbling.Rules;
using Grubbling.Solar;
using Grubbling.Weather;

namespace Grubbling.DayPlans;

// Makes the day plan when one is due. The planner calls it on every pass, after the goals and before the goal checks.
// It does nothing while no adjustment runs, and nothing without prices, because the AI has nothing to plan from.
// Transient: it holds the AI call, which holds the typed HTTP client.
public sealed class DayPlanRunner(
    DayPlanStore store,
    DaysAheadStore daysAhead,
    DayPlanMaker maker,
    HomeOverview overview,
    ReviewHistory reviews,
    InstructionStore instructions,
    DayPlanWatchFiring watches,
    AdjustmentLessonStore lessons,
    AdjustmentStateStore changes,
    PriceForecasts forecasts,
    WeatherForecasts weather,
    HeatModelStore heatModels,
    QuotaStore quotas,
    OverrideTracker overrides,
    HomeStore homeStore,
    PlannerStatus goalPlans,
    SolarForecasts solarForecasts,
    ActionLog log,
    RunStore runs,
    TimeProvider timeProvider)
{
    // The reason of a plan the user asked for with the button.
    public const string ByHandReason = "Asked for by hand";

    public async Task RunDueAsync(TimeZoneInfo zone, PriceList? prices, CancellationToken ct)
    {
        await RunAsync(zone, prices, byHand: false, ct);
    }

    // Makes the plan now, for the button, without waiting for the due rules or the hold. Null when there is nothing to
    // plan from: no prices, or no active adjustment.
    public Task<DayPlan?> RemakeAsync(TimeZoneInfo zone, PriceList? prices, CancellationToken ct)
    {
        return RunAsync(zone, prices, byHand: true, ct);
    }

    async Task<DayPlan?> RunAsync(TimeZoneInfo zone, PriceList? prices, bool byHand, CancellationToken ct)
    {
        if (prices is null || prices.Slots.Count == 0)
        {
            return null;
        }

        var active = await ActiveAdjustmentsAsync(ct);
        if (active.Count == 0)
        {
            return null;
        }

        var nowUtc = timeProvider.GetUtcNow();
        var today = PriceTime.DateOf(nowUtc, zone);
        var facts = new DayPlanFacts(
            nowUtc,
            today,
            DayPlanKeys.Prices(prices),
            DayPlanKeys.Adjustments(active),
            store.LastMadeThisRunUtc);

        // A watch item that came true since the newest plan is read on every pass, so the plan can be made again.
        var last = await store.LoadAsync(ct);
        facts = facts with { Watched = last is null ? null : await watches.FirstAsync(last, ct) };

        // A person who changes a device by hand changes what the plan can count on, so the plan is made again once.
        facts = facts with { ChangedByHand = last is null ? null : await ChangedByHandAsync(last, active, nowUtc, ct) };

        var trigger = byHand ? ByHandReason : DayPlanDue.Reason(last, facts);
        if (trigger is null)
        {
            return null;
        }

        var plan = await MakeAsync(trigger, active, prices, zone, facts, last, ct);
        await store.SaveAsync(plan, ct);
        await log.AddAsync(LogEntryOf(plan, zone), ct);
        return plan;
    }

    async Task<List<Instruction>> ActiveAdjustmentsAsync(CancellationToken ct)
    {
        var all = await instructions.ListAsync(ct);
        return ActiveAdjustments.Of(all);
    }

    // The setting each changed device goes back to, read before its change. While a raise runs, the device shows the
    // raised value, so this is the only place the real normal setting is known.
    async Task<Dictionary<string, decimal>> PutBackValuesAsync(CancellationToken ct)
    {
        var values = new Dictionary<string, decimal>();
        foreach (var record in await changes.ListAsync(ct))
        {
            if (record.ReturnValue is { } value)
            {
                values[record.EntityId] = value;
            }
        }

        return values;
    }

    // The sun the goals leave. They are planned earlier in the same pass, so their runs are known here.
    async Task<SolarInput?> SolarLeftAsync(TimeZoneInfo zone, DateTimeOffset nowUtc, CancellationToken ct)
    {
        var home = await homeStore.LoadAsync(ct);
        var solar = await solarForecasts.PlanAsync(home.Energy, ct);
        var all = await instructions.ListAsync(ct);
        var goalRuns = all
            .Where(instruction => instruction.Status == InstructionStatus.Active && instruction.Goal is not null)
            .SelectMany(goal => PlannedLoads.RunsOf(goal, goalPlans, home))
            .ToList();

        return DayPlanSolar.Of(solar, goalRuns, nowUtc, zone);
    }

    // The first override of an adjustment's device that began after the plan was made. An override from before the plan
    // was already known to it.
    async Task<ManualOverride?> ChangedByHandAsync(DayPlan last, List<Instruction> active, DateTimeOffset nowUtc, CancellationToken ct)
    {
        var entityIds = active.Select(instruction => instruction.Adjustment!.EntityId).ToHashSet();
        var current = await overrides.ActiveOverridesAsync(nowUtc, ct);

        return current.FirstOrDefault(item =>
            entityIds.Contains(item.EntityId)
            && item.StartedUtc is { } started
            && started > last.MadeAtUtc);
    }

    static string? HandText(ManualOverride? changed, TimeZoneInfo zone)
    {
        if (changed is null)
        {
            return null;
        }

        var until = TimeZoneInfo.ConvertTime(changed.UntilUtc, zone).ToString("HH:mm", CultureInfo.InvariantCulture);
        return $"{changed.EntityId} was changed by hand. Grubbling leaves it alone until {until}.";
    }

    // The AI reads the home, the prices and the plan before this one. Code then checks what it wrote. If the AI gave no
    // usable answer, what is left of the plan before goes on.
    async Task<DayPlan> MakeAsync(
        string trigger, List<Instruction> active, PriceList prices, TimeZoneInfo zone, DayPlanFacts facts, DayPlan? last, CancellationToken ct)
    {
        var home = await overview.BuildAsync(ct);
        var devices = EntityChecks.IndexDevices(home);
        var recent = await reviews.DescribeAsync(facts.Today, ct);
        var learned = await lessons.TextsAsync(ct);
        var forecast = await forecasts.ReadAsync(zone, ct);
        var happened = facts.Watched?.Text ?? HandText(facts.ChangedByHand, zone);
        var putBack = await PutBackValuesAsync(ct);
        var outdoor = await weather.ReadAsync(ct);
        var models = await heatModels.LoadAsync(ct);
        var look = await daysAhead.LoadAsync(ct);
        var counts = await QuotaStatusReader.ReadAsync(quotas, active, zone, facts.NowUtc, ct);
        var solar = await SolarLeftAsync(zone, facts.NowUtc, ct);
        var runRecords = await runs.ListAsync(ct);
        var input = DayPlanInputBuilder.Build(
            facts.NowUtc, zone, prices, active, devices, recent, learned, happened, forecast, putBack, outdoor, models, home.Notes, last, look, counts, home.Handbooks, solar, runRecords);

        var answer = await maker.WriteAsync(input, ct);
        if (answer.Plan is null)
        {
            return PlanWithoutAi.Make(trigger, facts, last, active, answer.Failure);
        }

        var lastPriceUtc = prices.Slots.Max(slot => slot.EndUtc);
        // The periods come first, because a run may be longer only inside a stretch the plan itself calls cheap.
        var periods = DayPlanPeriodChecks.Check(answer.Plan.Periods, new PeriodFacts(input, facts.Today, zone));
        var steps = DayPlanStepChecks.Check(answer.Plan.Steps, new StepFacts(input, devices, lastPriceUtc, zone, facts.NowUtc, periods));
        var watch = DayPlanWatchChecks.MarkTrueNow(DayPlanWatchChecks.Check(answer.Plan.Watch, input), devices);

        return new DayPlan(
            Day: facts.Today,
            MadeAtUtc: facts.NowUtc,
            Trigger: trigger,
            Outlook: answer.Plan.Outlook,
            Steps: steps.Kept,
            Struck: steps.Struck,
            Watch: watch,
            FromAi: true,
            ModelName: answer.ModelName,
            PriceFingerprint: facts.PriceFingerprint,
            AdjustmentsKey: facts.AdjustmentsKey)
        {
            Periods = periods
        };
    }

    static LogEntry LogEntryOf(DayPlan plan, TimeZoneInfo zone)
    {
        return new LogEntry
        {
            TimeUtc = plan.MadeAtUtc,
            Kind = LogKinds.DayPlan,
            Message = plan.Outlook,
            Details = DayPlanLog.Details(plan, zone),
            Blocks = plan.Steps.Select(step => new LogBlock(step.StartUtc, step.EndUtc)).ToList()
        };
    }
}
