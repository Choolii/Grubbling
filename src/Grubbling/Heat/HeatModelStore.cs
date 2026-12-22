using Grubbling.Settings;
using Grubbling.Storage;

namespace Grubbling.Heat;

// Keeps the newest heat model of each building in heatmodel.json. Register it as a singleton: the JsonFile inside holds the
// lock for the file.
public sealed class HeatModelStore(GrubblingSettings settings)
{
    // Enough for a house with a garage, a cabin and a workshop. More would make the day plan's input long.
    public const int MaxBuildings = 6;

    const string FileName = "heatmodel.json";

    readonly JsonFile<HeatModelFile> file = new(Path.Combine(settings.DataDirectory, FileName));

    // The models by building name, in the order they were first saved.
    public async Task<List<HeatModel>> LoadAsync(CancellationToken ct = default)
    {
        var data = await file.LoadAsync(ct);
        return data.Models;
    }

    // Replaces the building's model, or adds it. False when the building is new and MaxBuildings are already saved.
    public async Task<bool> SaveAsync(HeatModel model, CancellationToken ct = default)
    {
        var saved = false;
        await file.ChangeAsync(data =>
        {
            var index = data.Models.FindIndex(item => SameBuilding(item.Building, model.Building));
            if (index >= 0)
            {
                data.Models[index] = model;
                saved = true;
            }
            else if (data.Models.Count < MaxBuildings)
            {
                data.Models.Add(model);
                saved = true;
            }
        }, ct);

        return saved;
    }

    // Takes the building away, such as one the agent named wrongly. False when there was none by that name.
    public async Task<bool> RemoveAsync(string building, CancellationToken ct = default)
    {
        var removed = false;
        await file.ChangeAsync(data => removed = data.Models.RemoveAll(item => SameBuilding(item.Building, building)) > 0, ct);
        return removed;
    }

    static bool SameBuilding(string first, string second)
    {
        return string.Equals(first.Trim(), second.Trim(), StringComparison.OrdinalIgnoreCase);
    }
}

// The shape of heatmodel.json. JsonFile needs a class with an empty constructor, and a missing file reads as an empty one.
public sealed class HeatModelFile
{
    public List<HeatModel> Models { get; set; } = [];
}
