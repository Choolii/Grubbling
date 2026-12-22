using System.Collections.Concurrent;
using Grubbling.HomeAssistant;

namespace Grubbling.HomeModel;

// The latest state of every entity, kept in memory. Conditions are checked against this instead of asking
// Home Assistant every time, so a check costs no network call and sees each change as soon as it arrives.
public sealed class StateCache
{
    // Replaced as a whole by Load. Readers always see either the old map or the new one, never a half-filled one.
    ConcurrentDictionary<string, EntityState> states = new();

    // Replaces everything. The new map is built first and then swapped in, so the cache is never empty during a reload.
    public void Load(IEnumerable<EntityState> latest)
    {
        var next = new ConcurrentDictionary<string, EntityState>();
        foreach (var state in latest)
        {
            next[state.EntityId] = state;
        }

        Volatile.Write(ref states, next);
    }

    // Removed entities have no NewState, so they leave the cache.
    public void Apply(StateChange change)
    {
        var current = Volatile.Read(ref states);
        if (change.NewState is null)
        {
            current.TryRemove(change.EntityId, out _);
            return;
        }

        // Events are processed in order, but a snapshot can be loaded after an event that is newer than it. An event
        // older than what is cached is therefore stale and is ignored, so it cannot undo a newer state.
        if (current.TryGetValue(change.EntityId, out var known) && change.NewState.LastChanged < known.LastChanged)
        {
            return;
        }

        current[change.EntityId] = change.NewState;
    }

    public EntityState? Get(string entityId)
    {
        var current = Volatile.Read(ref states);
        return current.TryGetValue(entityId, out var state) ? state : null;
    }
}
