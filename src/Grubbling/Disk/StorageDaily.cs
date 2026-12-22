using Grubbling.Executor;

namespace Grubbling.Disk;

// Saves one reading of the disk and the recorder each day, for the trend on the storage page, and warns when the disk is
// filling up. Reading the history is
// heavy, so the day is checked first: when today already has its reading, nothing is read. It only reads.
// Register it as a singleton: it remembers its last try, so a read that keeps failing is tried once an hour, not once a
// minute on every planner pass.
public sealed class StorageDaily(StorageReader reader, StorageHistory history, ActionLog log, TimeProvider timeProvider)
{
    static readonly TimeSpan RetryAfter = TimeSpan.FromHours(1);

    DateTimeOffset? lastTryUtc;

    public async Task RecordDueAsync(TimeZoneInfo zone, CancellationToken ct)
    {
        var nowUtc = timeProvider.GetUtcNow();
        if (lastTryUtc is { } tried && nowUtc - tried < RetryAfter)
        {
            return;
        }

        // The day is the home's local day. The server may run in another zone, and midnight must be the home's midnight.
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(nowUtc, zone).DateTime);
        if (await history.HasDayAsync(today, ct))
        {
            return;
        }

        lastTryUtc = nowUtc;
        var facts = await reader.ReadAsync(_ => true, ct);
        await KeepAsync(ReadingOf(today, facts), ct);
    }

    // A warning in the action log shows on the Home tab, and goes to the phone when the user named a notify service.
    // Internal so the tests can give it a disk that is full.
    internal async Task KeepAsync(StorageReading reading, CancellationToken ct)
    {
        var warning = DiskWarning.For(reading, await history.ListAsync(ct));
        if (warning is not null)
        {
            await log.AddAsync(new LogEntry { TimeUtc = timeProvider.GetUtcNow(), Kind = LogKinds.Warning, Message = warning }, ct);
        }

        await history.SaveDayAsync(reading with { Warned = warning is not null }, ct);
    }

    public static StorageReading ReadingOf(DateOnly day, StorageFacts facts)
    {
        return new StorageReading(
            day,
            facts.Disk?.UsedPercent,
            facts.Disk?.FreeGb,
            RecorderPerDayOf(facts.Recorder),
            InfluxPerDayOf(facts.Influx));
    }

    // A failed read is no reading, so the trend does not show a quiet day that never was.
    static int? RecorderPerDayOf(RecorderFacts recorder)
    {
        return recorder.Error is null ? recorder.WritesPerDay : null;
    }

    static int? InfluxPerDayOf(InfluxFacts? influx)
    {
        if (influx is null || influx.Error is not null)
        {
            return null;
        }

        return influx.PointsPerDay;
    }
}
