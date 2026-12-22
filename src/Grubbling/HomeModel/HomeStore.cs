using Grubbling.Prices;
using Grubbling.Settings;
using Grubbling.Storage;

namespace Grubbling.HomeModel;

// Keeps HomeData in one JSON file inside the data folder.
public sealed class HomeStore(GrubblingSettings settings)
{
    const string FileName = "home.json";

    // One JsonFile per store, so its lock covers every read and write of this file.
    readonly JsonFile<HomeData> file = new(Path.Combine(settings.DataDirectory, FileName));

    public string FilePath => file.FilePath;

    public Task<HomeData> LoadAsync(CancellationToken ct = default)
    {
        return file.LoadAsync(ct);
    }

    // A change to the home's data under the file's lock, for a store that keeps one part of it (see HandbookStore).
    public Task ChangeAsync(Action<HomeData> change, CancellationToken ct = default)
    {
        return file.ChangeAsync(change, ct);
    }

    public async Task SaveProfileAsync(DeviceProfile profile, CancellationToken ct = default)
    {
        await file.ChangeAsync(data => UpsertProfile(data, profile), ct);
    }

    // Several profiles in one write, so an approval of many groups saves once.
    public async Task SaveProfilesAsync(List<DeviceProfile> profiles, CancellationToken ct = default)
    {
        await file.ChangeAsync(data =>
        {
            foreach (var profile in profiles)
            {
                UpsertProfile(data, profile);
            }
        }, ct);
    }

    public async Task<MemoryNote> AddNoteAsync(string text, string? entityId, CancellationToken ct = default)
    {
        var note = new MemoryNote
        {
            Id = Guid.NewGuid().ToString("N")[..8],
            Text = text,
            EntityId = entityId,
            CreatedUtc = DateTimeOffset.UtcNow
        };

        await file.ChangeAsync(data => data.Notes.Add(note), ct);
        return note;
    }

    public async Task<bool> DeleteNoteAsync(string id, CancellationToken ct = default)
    {
        var found = false;

        await file.ChangeAsync(data =>
        {
            found = data.Notes.RemoveAll(note => note.Id == id) > 0;
        }, ct);

        return found;
    }

    // The recipe is saved with its sensor. Null means the default recipe, which is what a sensor set without a recipe gets.
    public async Task SetPriceSensorAsync(string entityId, PriceRecipe? recipe = null, CancellationToken ct = default)
    {
        await file.ChangeAsync(data =>
        {
            data.PriceSensorEntityId = entityId;
            data.PriceRecipe = recipe;
        }, ct);
    }

    // A learned recipe takes the place of the saved one, but only while the sensor is still the one it was learned for.
    // The one it replaces is kept as PreviousRecipe, for reference. False when the sensor changed meanwhile.
    public async Task<bool> ReplacePriceRecipeAsync(string sensorId, PriceRecipe recipe, CancellationToken ct = default)
    {
        var replaced = false;

        await file.ChangeAsync(data =>
        {
            if (data.PriceSensorEntityId != sensorId)
            {
                return;
            }

            data.PreviousRecipe = data.PriceRecipe;
            data.PriceRecipe = recipe;
            replaced = true;
        }, ct);

        return replaced;
    }

    public async Task SetAllowOnlineLookupAsync(bool allow, CancellationToken ct = default)
    {
        await file.ChangeAsync(data =>
        {
            data.AllowOnlineLookup = allow;
        }, ct);
    }

    // Null turns the forecast off. The caller checks the zone first.
    public async Task SetPriceForecastAsync(PriceForecastSource? source, CancellationToken ct = default)
    {
        await file.ChangeAsync(data =>
        {
            data.PriceForecast = source;
        }, ct);
    }

    // Automatic setup is allowed to fill an empty setting, never to replace the user's choice.
    public async Task<PriceForecastSource?> SetPriceForecastIfMissingAsync(PriceForecastSource source, CancellationToken ct = default)
    {
        PriceForecastSource? selected = null;
        await file.ChangeAsync(data =>
        {
            data.PriceForecast ??= source;
            selected = data.PriceForecast;
        }, ct);

        return selected;
    }

    // The caller checks the settings first (see EnergySettingsRules).
    public async Task SetEnergyAsync(EnergySettings settings, CancellationToken ct = default)
    {
        await file.ChangeAsync(data =>
        {
            data.Energy = settings;
        }, ct);
    }

    static void UpsertProfile(HomeData data, DeviceProfile profile)
    {
        data.Devices.RemoveAll(device => device.EntityId == profile.EntityId);
        data.Devices.Add(profile);
    }
}
