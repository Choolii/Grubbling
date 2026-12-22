using Grubbling.Settings;
using Grubbling.Storage;

namespace Grubbling.Outlook;

// Keeps only the newest look at the coming days, in daysahead.json. Register it as a singleton: the JsonFile inside holds
// the lock for the file.
public sealed class DaysAheadStore(GrubblingSettings settings)
{
    readonly JsonFile<DaysAheadFile> file = new(Path.Combine(settings.DataDirectory, "daysahead.json"));

    // Null until one has been made.
    public async Task<DaysAhead?> LoadAsync(CancellationToken ct = default)
    {
        var data = await file.LoadAsync(ct);
        return data.Latest;
    }

    public async Task SaveAsync(DaysAhead latest, CancellationToken ct = default)
    {
        await file.ChangeAsync(data => data.Latest = latest, ct);
    }
}

public sealed class DaysAheadFile
{
    public DaysAhead? Latest { get; set; }
}
