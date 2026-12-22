using Grubbling.Settings;
using Grubbling.Storage;

namespace Grubbling.DayPlans;

// Keeps the runs of the devices that run in turns, in runs.json. Register it as a singleton: the JsonFile inside holds the
// lock for the file.
public sealed class RunStore(GrubblingSettings settings)
{
    const string FileName = "runs.json";

    readonly JsonFile<List<RunRecord>> file = new(Path.Combine(settings.DataDirectory, FileName));

    public Task<List<RunRecord>> ListAsync(CancellationToken ct = default)
    {
        return file.LoadAsync(ct);
    }

    // A record replaces the one before it for the same device.
    public Task PutAsync(RunRecord record, CancellationToken ct = default)
    {
        return file.ChangeAsync(records =>
        {
            records.RemoveAll(item => item.EntityId == record.EntityId);
            records.Add(record);
        }, ct);
    }

    public Task DropAsync(string entityId, CancellationToken ct = default)
    {
        return file.ChangeAsync(records => records.RemoveAll(item => item.EntityId == entityId), ct);
    }
}
