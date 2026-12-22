using System.Globalization;
using Grubbling.Agents;
using Grubbling.Executor;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;
using Grubbling.Rules;

namespace Grubbling.Expectations;

// Checks that a run or a raise did what it should, with the sensor and the limit the drafter wrote (see AdjustmentEffect).
// A device can show the right mode and still do nothing, such as a heat pump that is "heat" but draws 3 W. An effect that
// shows in time is dropped quietly; one that does not is written in the log. Transient.
public sealed class EffectCheck(PendingEffects pending, StateCache states, OverrideTracker overrides, ActionLog log, AgentEvents events)
{
    public const string SwitchedOn = "switched on";

    public const string Raised = "raised";

    // Called right after a run started or a raise went through. A rise needs a reading to count from, so without one
    // nothing is expected.
    public void Expect(string instructionId, string entityId, string started, AdjustmentEffect? effect, DateTimeOffset nowUtc)
    {
        if (effect is null)
        {
            return;
        }

        var baseline = ValueOf(effect.SensorId);
        if (effect.Rise is not null && baseline is null)
        {
            return;
        }

        var due = nowUtc.AddMinutes(effect.WithinMinutes);
        pending.Add(new PendingEffect(instructionId, entityId, started, effect, baseline, nowUtc, due));
    }

    public async Task CheckAsync(DateTimeOffset nowUtc, CancellationToken ct)
    {
        foreach (var effect in pending.All())
        {
            await CheckOneAsync(effect, nowUtc, ct);
        }
    }

    async Task CheckOneAsync(PendingEffect effect, DateTimeOffset nowUtc, CancellationToken ct)
    {
        var value = ValueOf(effect.Effect.SensorId);
        if (IsMet(effect, value))
        {
            pending.Remove(effect);
            return;
        }

        if (nowUtc < effect.DueUtc)
        {
            return;
        }

        pending.Remove(effect);

        // The person took the device in the meantime, so what it did is theirs to judge.
        if (await overrides.IsOverriddenAsync(effect.EntityId, nowUtc, ct))
        {
            return;
        }

        await WarnAsync(effect, value, nowUtc, ct);
    }

    static bool IsMet(PendingEffect effect, decimal? value)
    {
        if (value is null)
        {
            return false;
        }

        if (effect.Effect.Above is { } above)
        {
            return value > above;
        }

        return value - effect.Baseline >= effect.Effect.Rise;
    }

    async Task WarnAsync(PendingEffect effect, decimal? value, DateTimeOffset nowUtc, CancellationToken ct)
    {
        var entry = new LogEntry
        {
            TimeUtc = nowUtc,
            Kind = LogKinds.Warning,
            InstructionId = effect.InstructionId,
            EntityId = effect.EntityId,
            Message = MissText(effect, value)
        };

        await log.AddAsync(entry, ct);

        // An agent that listens may look into why, such as the troubleshooter (see ReadyMadeAgents).
        events.Publish(GrubblingEventKinds.ExpectationMissed, $"{entry.Message} Instruction {effect.InstructionId}.");
    }

    // Such as "Electrolux wp71 was switched on, but Plug power is 3 W, not over 500 W, after 5 minutes."
    string MissText(PendingEffect effect, decimal? value)
    {
        var device = NameOf(effect.EntityId);
        var sensor = NameOf(effect.Effect.SensorId);
        var unit = UnitOf(effect.Effect.SensorId);
        var minutes = effect.Effect.WithinMinutes;

        if (value is null)
        {
            return $"{device} was {effect.Started}, but {sensor} has no reading after {minutes} minutes, so Grubbling cannot tell whether it worked.";
        }

        if (effect.Effect.Above is { } above)
        {
            return $"{device} was {effect.Started}, but {sensor} is {Number(value.Value)}{unit}, not over {Number(above)}{unit}, after {minutes} minutes.";
        }

        var rose = value.Value - effect.Baseline!.Value;
        return $"{device} was {effect.Started}, but {sensor} rose {Number(rose)}{unit}, not {Number(effect.Effect.Rise!.Value)}{unit}, in {minutes} minutes.";
    }

    decimal? ValueOf(string entityId)
    {
        var state = states.Get(entityId);
        return state is null ? null : DeviceReadings.NumberOf(state);
    }

    string NameOf(string entityId)
    {
        var state = states.Get(entityId);
        return state is null ? entityId : HomeOverview.ResolveName(state);
    }

    string UnitOf(string entityId)
    {
        var state = states.Get(entityId);
        var unit = state is null ? null : HomeOverview.ReadText(state, "unit_of_measurement");
        return string.IsNullOrEmpty(unit) ? string.Empty : $" {unit}";
    }

    static string Number(decimal value)
    {
        return value.ToString("0.##", CultureInfo.InvariantCulture);
    }
}
