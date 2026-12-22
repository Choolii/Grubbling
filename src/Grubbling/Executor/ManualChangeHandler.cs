using System.Globalization;
using System.Text.Json;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;
using Grubbling.Rules;

namespace Grubbling.Executor;

// Decides what a change made by a person means. A change becomes an override only when a goal or a planned action
// uses that device. A device nobody uses is left alone, and so is a change Grubbling made itself.
public sealed class ManualChangeHandler(
    OverrideTracker overrides,
    InstructionStore instructions,
    PlanQueue plan,
    ActionLog log,
    HomeClock clock,
    TimeProvider timeProvider)
{
    public async Task HandleAsync(StateChange change, CancellationToken ct)
    {
        if (!overrides.IsManualChange(change))
        {
            return;
        }

        if (!await IsTargetedAsync(change.EntityId, ct))
        {
            return;
        }

        await StartOverrideAsync(change, ct);
    }

    async Task StartOverrideAsync(StateChange change, CancellationToken ct)
    {
        var nowUtc = timeProvider.GetUtcNow();
        var until = OverrideTracker.DefaultUntil(nowUtc);
        await overrides.StartOverrideAsync(change.EntityId, until, ct);

        var resumes = await clock.ToLocalAsync(until, ct);
        var time = resumes.ToString("HH:mm", CultureInfo.InvariantCulture);

        var entry = new LogEntry
        {
            TimeUtc = nowUtc,
            Kind = LogKinds.Override,
            EntityId = change.EntityId,
            Message = $"You changed {FriendlyName(change)} by hand. Grubbling leaves it alone until {time}.",
            Details =
            [
                new LogDetail("New state", change.NewState?.State ?? "unknown"),
                new LogDetail("Holds back until", time)
            ]
        };

        await log.AddAsync(entry, ct);
    }

    // A device is targeted by an active goal or adjustment, or by a planned action that has not run yet. Rules are not
    // listed here: they run as Home Assistant automations, which Grubbling does not hold back, so an override could not stop them.
    async Task<bool> IsTargetedAsync(string entityId, CancellationToken ct)
    {
        var all = await instructions.ListAsync(ct);
        var targeted = all.Any(instruction =>
            instruction.Status == InstructionStatus.Active
            && (instruction.Goal?.EntityId == entityId || instruction.Adjustment?.EntityId == entityId));

        if (targeted)
        {
            return true;
        }

        var planned = await plan.ListAsync(ct);
        return planned.Any(item => item.EntityId == entityId);
    }

    // The user's name for the device, such as "Floor heating". The entity id is the fallback.
    static string FriendlyName(StateChange change)
    {
        var attributes = change.NewState?.Attributes;
        if (attributes is not null
            && attributes.TryGetValue("friendly_name", out var name)
            && name.ValueKind == JsonValueKind.String
            && name.GetString() is { } text)
        {
            return text;
        }

        return change.EntityId;
    }
}
