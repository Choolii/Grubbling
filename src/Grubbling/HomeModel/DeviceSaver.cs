using Grubbling.HomeAssistant;
using Grubbling.Rules;

namespace Grubbling.HomeModel;

// Saves device profiles, whatever asks for them: the Devices page, or an inventory group the user approved. Every save
// goes through the same checks and the same protection pauses, so the rules live in one place. When one profile fails a
// check, nothing is saved.
public sealed class DeviceSaver(HomeAssistantClient homeAssistant, HomeStore store, ProtectionPauses pauses)
{
    public Task<DeviceSaveResult> SaveAsync(DeviceProfile profile, CancellationToken ct = default)
    {
        return SaveAllAsync([profile], ct);
    }

    public async Task<DeviceSaveResult> SaveAllAsync(List<DeviceProfile> profiles, CancellationToken ct = default)
    {
        foreach (var profile in profiles)
        {
            var problem = DeviceProfileRules.FindProblem(profile);
            if (problem is not null)
            {
                return DeviceSaveResult.Refused(problem);
            }
        }

        foreach (var profile in profiles)
        {
            DeviceProfileRules.TidyNicknames(profile);
            profile.EnergySensorId = string.IsNullOrWhiteSpace(profile.EnergySensorId) ? null : profile.EnergySensorId.Trim();
        }

        foreach (var profile in profiles)
        {
            if (!await homeAssistant.EntityExistsAsync(profile.EntityId, ct))
            {
                return DeviceSaveResult.Missing(profile.EntityId);
            }

            if (profile.EnergySensorId is { } sensorId && !await homeAssistant.EntityExistsAsync(sensorId, ct))
            {
                return DeviceSaveResult.Missing(sensorId);
            }
        }

        await store.SaveProfilesAsync(profiles, ct);

        // Rules and goals of a protected device are paused here, as soon as the device is protected.
        foreach (var profile in profiles)
        {
            await pauses.PauseOfDeviceAsync(profile.EntityId, ct);
        }

        return DeviceSaveResult.Success();
    }
}

// The answer of a save. Problem is null when everything was saved. NotFound says the problem is a missing entity, and
// not a value the checks refused, so the caller can answer 404 or 400.
public sealed record DeviceSaveResult(string? Problem, bool NotFound)
{
    public bool Saved => Problem is null;

    public static DeviceSaveResult Refused(string problem) => new(problem, false);

    public static DeviceSaveResult Missing(string entityId) => new($"Home Assistant has no entity '{entityId}'.", true);

    public static DeviceSaveResult Success() => new(null, false);
}
