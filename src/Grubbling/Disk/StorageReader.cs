using Microsoft.Extensions.Logging;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;
using Grubbling.Settings;

namespace Grubbling.Disk;

// Measures what fills the disk: free space, the recorder's rows and InfluxDB's points. Only reads, never deletes.
// The writes are counted over a few hours and scaled to a day, so a read stays quick even on a big home.
public sealed class StorageReader(
    HomeAssistantClient homeAssistant,
    InfluxClient influx,
    GrubblingSettings settings,
    TimeProvider timeProvider,
    ILogger<StorageReader> logger)
{
    public const int WindowHours = 6;

    public const int TopWriterCount = 20;

    const int HoursPerDay = 24;

    const double BytesPerGb = 1024d * 1024 * 1024;

    // covers says which entities may be named. The totals always count the whole home.
    public async Task<StorageFacts> ReadAsync(Func<string, bool> covers, CancellationToken ct = default)
    {
        var kinds = await ReadKindsAsync(ct);

        return new StorageFacts
        {
            Disk = ReadDisk(),
            Recorder = await ReadRecorderAsync(kinds, covers, ct),
            Influx = await ReadInfluxAsync(kinds, covers, ct)
        };
    }

    DiskSpace? ReadDisk()
    {
        try
        {
            var drive = new DriveInfo(Path.GetFullPath(settings.DataDirectory));
            var total = drive.TotalSize / BytesPerGb;
            var free = drive.AvailableFreeSpace / BytesPerGb;
            var used = total == 0 ? 0 : Math.Round(100 * (total - free) / total, 1);

            return new DiskSpace(Math.Round(total, 1), Math.Round(free, 1), used);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            logger.LogWarning("Could not read the disk space of {Folder}: {Message}", settings.DataDirectory, ex.Message);
            return null;
        }
    }

    async Task<RecorderFacts> ReadRecorderAsync(Dictionary<string, string> kinds, Func<string, bool> covers, CancellationToken ct)
    {
        var from = timeProvider.GetUtcNow().AddHours(-WindowHours);

        Dictionary<string, int> changes;
        try
        {
            changes = await homeAssistant.CountRecordedChangesAsync(kinds.Keys, from, ct);
        }
        catch (HttpRequestException ex)
        {
            return new RecorderFacts { Error = $"Could not read the recorder's history: {ex.Message}" };
        }

        var perDay = ScaleToDay(changes);
        return new RecorderFacts
        {
            WritesPerDay = perDay.Values.Sum(),
            TopWriters = TopWriters(perDay, kinds, covers),
            WritesByEntity = perDay,
            Recorded = new HashSet<string>(changes.Keys, StringComparer.Ordinal)
        };
    }

    async Task<InfluxFacts?> ReadInfluxAsync(Dictionary<string, string> kinds, Func<string, bool> covers, CancellationToken ct)
    {
        if (!influx.Settings.IsSet)
        {
            return null;
        }

        var facts = new InfluxFacts { Database = influx.Settings.Database };

        InfluxCounts counts;
        try
        {
            counts = await influx.ReadAsync(WindowHours, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException)
        {
            facts.Error = $"Could not read InfluxDB: {ex.Message}";
            return facts;
        }

        var perDay = ScaleToDay(counts.PointsByEntity);
        facts.Retentions = counts.Retentions;
        facts.KeepsForever = counts.Retentions.Any(policy => policy.IsDefault && policy.KeepsForever);
        facts.PointsPerDay = perDay.Values.Sum();
        facts.TopWriters = TopWriters(perDay, kinds, covers);
        facts.PointsByEntity = perDay;

        return facts;
    }

    // The device class of each entity, so the AI sees "voltage" or "signal_strength" without a call per entity.
    async Task<Dictionary<string, string>> ReadKindsAsync(CancellationToken ct)
    {
        var kinds = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var state in await homeAssistant.GetStatesAsync(ct))
        {
            kinds[state.EntityId] = HomeOverview.ReadText(state, "device_class") ?? state.Domain;
        }

        return kinds;
    }

    static Dictionary<string, int> ScaleToDay(Dictionary<string, int> counts)
    {
        const int scale = HoursPerDay / WindowHours;
        return counts.ToDictionary(pair => pair.Key, pair => pair.Value * scale, StringComparer.Ordinal);
    }

    static List<EntityWrites> TopWriters(Dictionary<string, int> perDay, Dictionary<string, string> kinds, Func<string, bool> covers)
    {
        var total = perDay.Values.Sum();
        if (total == 0)
        {
            return [];
        }

        var top = perDay
            .Where(pair => pair.Value > 0 && covers(pair.Key))
            .OrderByDescending(pair => pair.Value)
            .Take(TopWriterCount);

        var writers = new List<EntityWrites>();
        foreach (var (entityId, count) in top)
        {
            var kind = kinds.GetValueOrDefault(entityId) ?? DomainOf(entityId);
            var percent = Math.Round(100.0 * count / total, 1);
            writers.Add(new EntityWrites(entityId, kind, count, percent));
        }

        return writers;
    }

    static string DomainOf(string entityId)
    {
        var dot = entityId.IndexOf('.');
        return dot < 0 ? entityId : entityId[..dot];
    }
}
