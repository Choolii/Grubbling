using System.Text.Json;
using Microsoft.Extensions.Logging;
using Grubbling.Executor;
using Grubbling.Expectations;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;
using Grubbling.Rules;

namespace Grubbling.DayPlans;

// Switches the devices that run in turns (see AdjustmentRuns) on for the day plan's runs, and off after them. The planner
// calls it on every pass, after the day plan. Like AdjustmentRunner, a pass looks at what should be true now, so a missed
// pass is made up on the next one. Every call goes through ServiceRunner, so dry run, protection, overrides and the log
// work as for any other call. Transient: it holds the service runner, which is transient too.
public sealed class RunSwitcher(
    DayPlanStore plans,
    InstructionStore instructions,
    RunStore runs,
    DeviceLookup devices,
    OverrideTracker overrides,
    ServiceRunner runner,
    EffectCheck effects,
    TimeProvider timeProvider,
    ILogger<RunSwitcher> logger)
{
    // A call that failed is tried again after this long, as for the other adjustments.
    public static readonly TimeSpan RetryAfter = AdjustmentActions.RetryAfter;

    // How long a run code started by itself is remembered for the day plan.
    public static readonly TimeSpan OwnStartsKept = TimeSpan.FromHours(24);

    const string OffMode = "off";

    public async Task RunAsync(CancellationToken ct)
    {
        var nowUtc = timeProvider.GetUtcNow();
        var plan = await plans.LoadAsync(ct);
        var active = await ActiveAsync(ct);
        var records = await runs.ListAsync(ct);

        // One device failing does not stop the others, so each is checked on its own.
        foreach (var entityId in DeviceIds(active, records))
        {
            await SafeRun.RunAsync(() => RunDeviceAsync(entityId, plan, active, records, nowUtc, ct), logger, LogLevel.Error, ct,
                "The runs of {EntityId} could not be carried out. They are checked again in a minute.", entityId);
        }
    }

    async Task RunDeviceAsync(string entityId, DayPlan? plan, List<Instruction> active, List<RunRecord> records, DateTimeOffset nowUtc, CancellationToken ct)
    {
        var record = records.FirstOrDefault(item => item.EntityId == entityId);
        if (record?.LastTryUtc is { } tried && nowUtc - tried < RetryAfter)
        {
            return;
        }

        var instruction = active.FirstOrDefault(item => item.Adjustment?.EntityId == entityId);
        var adjustment = instruction?.Adjustment;
        var state = await devices.FindStateAsync(entityId, ct);
        var temperature = await ReadTemperatureAsync(adjustment, nowUtc, ct);

        var situation = new RunSituation(
            EntityId: entityId,
            Adjustment: adjustment,
            Step: instruction is null || plan is null ? null : CoveringNow(plan, instruction.Id, nowUtc),
            Record: record,
            Overridden: await overrides.IsOverriddenAsync(entityId, nowUtc, ct),
            IsOn: IsOn(state),
            FloorProblem: RunTemperature.FloorProblem(temperature, adjustment?.GuardBelow),
            NowUtc: nowUtc,
            CeilingProblem: RunTemperature.CeilingProblem(temperature, adjustment?.GuardAbove));

        var outcome = RunDecision.Decide(situation);
        var instructionId = instruction?.Id ?? record?.InstructionId ?? string.Empty;
        await ActAsync(situation, instructionId, outcome, ct);
    }

    async Task ActAsync(RunSituation situation, string instructionId, RunOutcome outcome, CancellationToken ct)
    {
        switch (outcome)
        {
            case RunOutcome.Start:
                var step = situation.Step!;
                await StartAsync(situation, instructionId, step.Value, step.Reason, step.Cheap, isSafety: false, ct);
                break;

            case RunOutcome.StartSafety:
                await StartAsync(situation, instructionId, situation.Adjustment!.MinValue, SafetyReason(situation), cheap: false, isSafety: true, ct);
                break;

            case RunOutcome.Stop:
                await StopAsync(situation, instructionId, StopReason(situation), ct);
                break;

            case RunOutcome.SwitchOffWarm:
                await StopAsync(situation, instructionId, WarmReason(situation), ct);
                break;

            case RunOutcome.HandOver:
                await runs.PutAsync(situation.Record! with { IsOn = false, SinceUtc = situation.NowUtc }, ct);
                break;
        }
    }

    // The mode is switched on with a call of its own, the way a person does it. Some devices ignore the mode inside
    // set_temperature and stay off, as a sauna's heat pump did. The setting follows once the device is on. A switch,
    // such as a heater on a plug, is only turned on: it has no setting.
    async Task StartAsync(RunSituation situation, string instructionId, decimal value, string reason, bool cheap, bool isSafety, CancellationToken ct)
    {
        var isSwitch = AdjustmentRunChecks.IsSwitch(situation.EntityId);
        var outcome = isSwitch
            ? await CallAsync(instructionId, situation.EntityId, SwitchService(situation.EntityId, "turn_on"), [], reason, isRestore: false, ct)
            : await CallAsync(instructionId, situation.EntityId, "climate.set_hvac_mode", Mode(situation.Adjustment!.Runs!.OnMode), reason, isRestore: false, ct);

        if (IsChanged(outcome))
        {
            if (!isSwitch)
            {
                var setting = new Dictionary<string, JsonElement> { ["temperature"] = JsonSerializer.SerializeToElement(value) };
                var settingReason = $"The run's setting, {DayPlanText.Degrees(value)}.";
                await CallAsync(instructionId, situation.EntityId, "climate.set_temperature", setting, settingReason, isRestore: false, ct);
            }

            // A dry run switched nothing, so there is nothing to see.
            if (outcome == ActionOutcome.Ran)
            {
                effects.Expect(instructionId, situation.EntityId, EffectCheck.SwitchedOn, situation.Adjustment!.Effect, situation.NowUtc);
            }

            var started = new RunRecord
            {
                InstructionId = instructionId,
                EntityId = situation.EntityId,
                IsOn = true,
                SinceUtc = situation.NowUtc,
                Cheap = cheap,
                IsSafety = isSafety,
                OwnStartsUtc = OwnStarts(situation, isSafety)
            };

            await runs.PutAsync(started, ct);
            return;
        }

        // A run that did not start keeps the record as it was, so the rest after the last run still counts.
        var kept = situation.Record ?? new RunRecord { InstructionId = instructionId, EntityId = situation.EntityId, SinceUtc = DateTimeOffset.MinValue };
        await runs.PutAsync(kept with { LastTryUtc = situation.NowUtc }, ct);
    }

    // Switching off puts the device back, so it is allowed after the instruction was paused.
    async Task StopAsync(RunSituation situation, string instructionId, string reason, CancellationToken ct)
    {
        var outcome = AdjustmentRunChecks.IsSwitch(situation.EntityId)
            ? await CallAsync(instructionId, situation.EntityId, SwitchService(situation.EntityId, "turn_off"), [], reason, isRestore: true, ct)
            : await CallAsync(instructionId, situation.EntityId, "climate.set_hvac_mode", Mode(OffMode), reason, isRestore: true, ct);

        // A device switched on outside Grubbling's runs has no record yet. Once it is off, the rest starts from now.
        var record = situation.Record ?? new RunRecord { InstructionId = instructionId, EntityId = situation.EntityId, SinceUtc = situation.NowUtc };
        if (!IsChanged(outcome))
        {
            await runs.PutAsync(record with { LastTryUtc = situation.NowUtc }, ct);
            return;
        }

        // An adjustment that is gone needs no rest kept for it.
        if (situation.Adjustment is null)
        {
            await runs.DropAsync(situation.EntityId, ct);
            return;
        }

        await runs.PutAsync(record with { IsOn = false, SinceUtc = situation.NowUtc, LastTryUtc = null }, ct);
    }

    async Task<ActionOutcome> CallAsync(
        string instructionId,
        string entityId,
        string service,
        Dictionary<string, JsonElement> data,
        string reason,
        bool isRestore,
        CancellationToken ct)
    {
        var request = new ActionRequest
        {
            InstructionId = instructionId,
            Service = service,
            EntityId = entityId,
            Data = data,
            Reason = reason,
            IsRestore = isRestore
        };

        return await runner.RunAsync(request, ct);
    }

    static Dictionary<string, JsonElement> Mode(string mode)
    {
        return new Dictionary<string, JsonElement> { ["hvac_mode"] = JsonSerializer.SerializeToElement(mode) };
    }

    // switch.turn_on for a switch, input_boolean.turn_on for a helper.
    static string SwitchService(string entityId, string service)
    {
        return $"{entityId.Split('.')[0]}.{service}";
    }

    static string SafetyReason(RunSituation situation)
    {
        var minutes = situation.Adjustment!.Runs!.MaxMinutes;
        return $"{situation.FloorProblem} No run is planned, so Grubbling runs it for {minutes} minutes.";
    }

    static string WarmReason(RunSituation situation)
    {
        return $"{situation.CeilingProblem} It was on outside Grubbling's runs, so Grubbling switches it off.";
    }

    static string StopReason(RunSituation situation)
    {
        var runsNow = situation.Adjustment?.Runs;
        if (runsNow is null)
        {
            return "The instruction is no longer active, so the run is ended.";
        }

        // A step that ends right at the limit is simply over, so its end is named first.
        var record = situation.Record!;
        if (!record.IsSafety && situation.Step is null)
        {
            return "The planned run is over.";
        }

        if (situation.CeilingProblem is not null)
        {
            return $"{situation.CeilingProblem} It is warm enough, so the run is ended.";
        }

        var limit = runsNow.LimitFor(record.Cheap);
        return $"It has run for {(int)limit.TotalMinutes} minutes, the longest run allowed.";
    }

    static List<DateTimeOffset> OwnStarts(RunSituation situation, bool isSafety)
    {
        var earlier = situation.Record?.OwnStartsUtc ?? [];
        var starts = earlier.Where(start => situation.NowUtc - start < OwnStartsKept).ToList();

        if (isSafety)
        {
            starts.Add(situation.NowUtc);
        }

        return starts;
    }

    // A dry run counts as a call that went through, so the record shows the run and its end.
    static bool IsChanged(ActionOutcome outcome)
    {
        return outcome is ActionOutcome.Ran or ActionOutcome.DryRun;
    }

    async Task<List<Instruction>> ActiveAsync(CancellationToken ct)
    {
        var all = await instructions.ListAsync(ct);
        return ActiveAdjustments.Of(all)
            .Where(instruction => instruction.Adjustment!.Runs is not null)
            .ToList();
    }

    // Every device an active adjustment runs, and every device with a run still going. A run of a paused or deleted
    // adjustment must still be ended.
    static List<string> DeviceIds(List<Instruction> active, List<RunRecord> records)
    {
        return active
            .Select(item => item.Adjustment!.EntityId)
            .Concat(records.Where(item => item.IsOn).Select(item => item.EntityId))
            .Where(entityId => !string.IsNullOrWhiteSpace(entityId))
            .Select(entityId => entityId!)
            .Distinct()
            .ToList();
    }

    static DayPlanStep? CoveringNow(DayPlan plan, string instructionId, DateTimeOffset nowUtc)
    {
        return plan.Steps.FirstOrDefault(step =>
            step.InstructionId == instructionId && step.StartUtc <= nowUtc && nowUtc < step.EndUtc);
    }

    static bool IsOn(EntityState? state)
    {
        return state is not null && state.State != OffMode && !StateValues.IsPlaceholder(state.State);
    }

    // The guard sensors are read once, and their average decides both the floor and the ceiling (see RunTemperature).
    async Task<RunTemperature.Reading?> ReadTemperatureAsync(Adjustment? adjustment, DateTimeOffset nowUtc, CancellationToken ct)
    {
        var states = new List<EntityState?>();
        foreach (var sensorId in adjustment?.GuardSensorIds ?? [])
        {
            states.Add(await devices.FindStateAsync(sensorId, ct));
        }

        return RunTemperature.Read(states, nowUtc);
    }
}
