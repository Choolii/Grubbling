using Grubbling.Settings;
using Grubbling.Storage;

namespace Grubbling.Switches;

// The on and off changes of the watched devices, kept in device-switches.json. Kept for two weeks, the same as the reviews,
// and never more than MaxEntries, so the file stays small enough to rewrite on every change.
public sealed class DeviceSwitchStore(GrubblingSettings settings)
{
    public const int MaxEntries = 3000;

    public static readonly TimeSpan Retention = TimeSpan.FromDays(14);

    const string FileName = "device-switches.json";

    // One JsonFile for the file, so its lock covers every write.
    readonly JsonFile<List<DeviceSwitch>> file = new(Path.Combine(settings.DataDirectory, FileName));

    public Task AddAsync(DeviceSwitch item, CancellationToken ct = default)
    {
        return file.ChangeAsync(items => AddCapped(items, item), ct);
    }

    // Oldest first, the order they were written in.
    public Task<List<DeviceSwitch>> AllAsync(CancellationToken ct = default)
    {
        return file.LoadAsync(ct);
    }

    // The age is counted from the new item, so the file needs no clock of its own.
    static void AddCapped(List<DeviceSwitch> items, DeviceSwitch item)
    {
        items.Add(item);
        items.RemoveAll(old => item.TimeUtc - old.TimeUtc > Retention);

        var extra = items.Count - MaxEntries;
        if (extra > 0)
        {
            items.RemoveRange(0, extra);
        }
    }
}
