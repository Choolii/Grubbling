using System.Collections.Concurrent;
using Grubbling.HomeAssistant;
using Grubbling.Settings;
using Grubbling.Storage;

namespace Grubbling.Executor;

// Finds the changes a person made by hand, and remembers the devices Grubbling should leave alone for a while.
public sealed class OverrideTracker(GrubblingSettings settings, TimeProvider timeProvider)
{
    // Long enough to finish what you were doing, short enough that Grubbling comes back the same day.
    public static readonly TimeSpan DefaultLength = TimeSpan.FromHours(3);

    // A service call takes a moment to show up as a state change. Anything inside this window is taken as ours.
    static readonly TimeSpan OwnCallWindow = TimeSpan.FromSeconds(30);

    // The domains whose target temperature is a setting a person changes by hand (see IsChanged).
    static readonly HashSet<string> SetpointDomains = ["climate", "water_heater"];

    const string FileName = "overrides.json";

    // Home Assistant does not reliably say who changed a device, so the only test is timing. Grubbling remembers
    // when it called each device, and a change that happened soon after one of its own calls is treated as ours.
    // This memory is only in RAM, because after a restart the window is over anyway.
    readonly ConcurrentDictionary<string, DateTimeOffset> lastOwnCalls = new();

    // Overrides must survive a restart, so they are saved. One JsonFile for the file keeps its lock in one place.
    readonly JsonFile<List<ManualOverride>> file = new(Path.Combine(settings.DataDirectory, FileName));

    public static DateTimeOffset DefaultUntil(DateTimeOffset nowUtc)
    {
        return nowUtc + DefaultLength;
    }

    // Called right before Grubbling calls a service on the device.
    public void RememberOwnCall(string entityId, DateTimeOffset nowUtc)
    {
        lastOwnCalls[entityId] = nowUtc;
    }

    // The change is compared with our own call using when the value changed (LastChanged), not when this event is
    // handled. Events can be processed late, for example while a slow rule runs, and a late look at the clock would
    // mistake our own call for a person's change.
    public bool IsManualChange(StateChange change)
    {
        if (change.OldState is null || change.NewState is null)
        {
            return false;
        }

        // Unavailable and unknown are not changes a person made. They come from restarts and dropped connections.
        if (StateValues.IsPlaceholder(change.OldState.State) || StateValues.IsPlaceholder(change.NewState.State))
        {
            return false;
        }

        if (!IsChanged(change.OldState, change.NewState))
        {
            return false;
        }

        // A setpoint change leaves last_changed where it was, so the time of the change is when the state was last touched.
        return !CalledRecently(change.EntityId, change.NewState.LastTouched);
    }

    // A climate's state is its mode, so a person turning its setpoint is only seen in the temperature attribute.
    // The setpoint counts as a change for these domains only.
    static bool IsChanged(EntityState before, EntityState after)
    {
        if (!string.Equals(before.State, after.State, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return SetpointDomains.Contains(after.Domain) && TemperatureOf(before) != TemperatureOf(after);
    }

    static string? TemperatureOf(EntityState state)
    {
        if (!state.Attributes.TryGetValue("temperature", out var value))
        {
            return null;
        }

        return value.GetRawText();
    }

    // The same timing test as IsManualChange, without its checks. Says whether a change is one of Grubbling's own calls, so
    // the cause of a switch can be named (see SwitchCauses).
    public bool IsOwnCall(StateChange change)
    {
        return change.NewState is not null && CalledRecently(change.EntityId, change.NewState.LastChanged);
    }

    // The override ends at untilUtc. Expired overrides are dropped on every save, so the file holds only what still matters.
    public Task StartOverrideAsync(string entityId, DateTimeOffset untilUtc, CancellationToken ct = default)
    {
        var replacement = new ManualOverride { EntityId = entityId, UntilUtc = untilUtc, StartedUtc = timeProvider.GetUtcNow() };
        return file.ChangeAsync(overrides =>
        {
            RemoveExpired(overrides);
            Upsert(overrides, replacement);
        }, ct);
    }

    public async Task<bool> IsOverriddenAsync(string entityId, DateTimeOffset nowUtc, CancellationToken ct = default)
    {
        var overrides = await file.LoadAsync(ct);
        return overrides.Any(item => item.EntityId == entityId && item.UntilUtc > nowUtc);
    }

    public async Task<List<ManualOverride>> ActiveOverridesAsync(DateTimeOffset nowUtc, CancellationToken ct = default)
    {
        var overrides = await file.LoadAsync(ct);
        return overrides.Where(item => item.UntilUtc > nowUtc).ToList();
    }

    // Returns false when no override was on file for the device. An override that already ended still counts as on file.
    public async Task<bool> ClearAsync(string entityId, CancellationToken ct = default)
    {
        var found = false;

        await file.ChangeAsync(overrides =>
        {
            found = overrides.RemoveAll(item => item.EntityId == entityId) > 0;
            RemoveExpired(overrides);
        }, ct);

        return found;
    }

    bool CalledRecently(string entityId, DateTimeOffset changedUtc)
    {
        if (!lastOwnCalls.TryGetValue(entityId, out var calledUtc))
        {
            return false;
        }

        // A change that is older than our call, or only just after it, is ours. Only a change clearly later is a person's.
        return changedUtc - calledUtc < OwnCallWindow;
    }

    void RemoveExpired(List<ManualOverride> overrides)
    {
        var nowUtc = timeProvider.GetUtcNow();
        overrides.RemoveAll(item => item.UntilUtc <= nowUtc);
    }

    // One override per device. A new one replaces the old one.
    static void Upsert(List<ManualOverride> overrides, ManualOverride replacement)
    {
        overrides.RemoveAll(item => item.EntityId == replacement.EntityId);
        overrides.Add(replacement);
    }
}
