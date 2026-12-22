using Grubbling.Settings;
using Grubbling.Storage;

namespace Grubbling.Disk;

// One reading of the disk and the recorder per day, in storage-history.json, for the trend on the storage page.
// Register it as a singleton: the JsonFile inside holds the lock for the file.
public sealed class StorageHistory(GrubblingSettings settings)
{
    // A reading older than this is dropped, so the file stays small.
    public const int KeepDays = 90;

    readonly JsonFile<StorageHistoryFile> file = new(Path.Combine(settings.DataDirectory, "storage-history.json"));

    // Oldest first.
    public async Task<List<StorageReading>> ListAsync(CancellationToken ct = default)
    {
        var data = await file.LoadAsync(ct);
        return data.Readings.OrderBy(reading => reading.Date).ToList();
    }

    public async Task<bool> HasDayAsync(DateOnly day, CancellationToken ct = default)
    {
        var data = await file.LoadAsync(ct);
        return data.Readings.Any(reading => reading.Date == day);
    }

    // A reading replaces the one before it for the same day, and days older than KeepDays are dropped.
    public Task SaveDayAsync(StorageReading reading, CancellationToken ct = default)
    {
        var oldest = reading.Date.AddDays(-KeepDays);
        return file.ChangeAsync(data =>
        {
            data.Readings.RemoveAll(item => item.Date == reading.Date || item.Date <= oldest);
            data.Readings.Add(reading);
        }, ct);
    }
}

public sealed class StorageHistoryFile
{
    public List<StorageReading> Readings { get; set; } = [];
}

// What the disk and the recorder held on one day of the home's zone. UsedPercent and FreeGb are null when the disk could
// not be read. InfluxPerDay is null when InfluxDB is not set up or could not be read, and RecorderPerDay when the
// recorder could not be read. The trend only draws the disk.
public sealed record StorageReading(DateOnly Date, double? UsedPercent, double? FreeGb, int? RecorderPerDay, int? InfluxPerDay)
{
    // True when the user was warned about the disk that day (see DiskWarning), so a full disk is not told about every day.
    public bool Warned { get; init; }
}
