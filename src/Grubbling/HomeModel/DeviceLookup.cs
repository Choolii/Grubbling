using System.Net;
using Grubbling.HomeAssistant;

namespace Grubbling.HomeModel;

// Looks up one device for a single action. Kept apart from HomeOverview, which builds the whole home for the UI and the AI.
public sealed class DeviceLookup(StateCache cache, HomeAssistantClient homeAssistant, HomeStore store)
{
    // One device, read fresh for a single action. The state comes from the cache the event socket keeps current, and
    // Home Assistant is asked only when the cache has no entry. The protection is never taken from a snapshot: a
    // device the user just protected must not be changed on an old answer. So the profile is read from the store here.
    // Returns null when the entity is unknown or is not a device Grubbling shows.
    public async Task<HomeDevice?> FindDeviceAsync(string entityId, CancellationToken ct = default)
    {
        var state = await FindStateAsync(entityId, ct);
        if (state is null || !HomeOverview.IsRelevant(state))
        {
            return null;
        }

        var home = await store.LoadAsync(ct);
        var profile = home.Devices.FirstOrDefault(device => device.EntityId == entityId);

        // Only what the action checks need. The room is not needed to act on a device, so it is left out.
        return new HomeDevice
        {
            EntityId = state.EntityId,
            Name = HomeOverview.ResolveName(state),
            Domain = state.Domain,
            State = state.State,
            Unit = HomeOverview.ReadText(state, "unit_of_measurement"),
            Profile = profile,
            IsProtected = HomeOverview.ResolveProtected(profile, state.Domain)
        };
    }

    // The latest state of any entity, from the cache when it has one. The planner uses this for devices and for the
    // price sensor. Null when the entity does not exist.
    public async Task<EntityState?> FindStateAsync(string entityId, CancellationToken ct = default)
    {
        return cache.Get(entityId) ?? await TryGetStateAsync(entityId, ct);
    }

    // A 404 means the entity does not exist, which is an answer, not a failure. Anything else is left to the caller.
    async Task<EntityState?> TryGetStateAsync(string entityId, CancellationToken ct)
    {
        try
        {
            return await homeAssistant.GetStateAsync(entityId, ct);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }
}
