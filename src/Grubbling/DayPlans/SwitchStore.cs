using Grubbling.Settings;
using Grubbling.Storage;

namespace Grubbling.DayPlans;

// Keeps the switches that are on when it is expensive, in switches.json. Register it as a singleton: the JsonFile inside
// holds the lock for the file.
public sealed class SwitchStore(GrubblingSettings settings)
{
    const string FileName = "switches.json";

    readonly JsonFile<List<SwitchRecord>> file = new(Path.Combine(settings.DataDirectory, FileName));

    public Task<List<SwitchRecord>> ListAsync(CancellationToken ct = default)
    {
        return file.LoadAsync(ct);
    }

    // A record replaces the one before it for the same device.
    public Task PutAsync(SwitchRecord record, CancellationToken ct = default)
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
