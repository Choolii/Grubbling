using Grubbling.Settings;
using Grubbling.Storage;

namespace Grubbling.DayPlans;

// Keeps what Grubbling changed on each device, in adjustments.json. Register it as a singleton: the JsonFile inside holds
// the lock for the file. The file is written only when a record changes, so a quiet pass never touches the disk.
public sealed class AdjustmentStateStore(GrubblingSettings settings)
{
    const string FileName = "adjustments.json";

    readonly JsonFile<List<AdjustmentRecord>> file = new(Path.Combine(settings.DataDirectory, FileName));

    public Task<List<AdjustmentRecord>> ListAsync(CancellationToken ct = default)
    {
        return file.LoadAsync(ct);
    }

    // A record replaces the one before it for the same device.
    public Task PutAsync(AdjustmentRecord record, CancellationToken ct = default)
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
