using Grubbling.Agents;
using Grubbling.HomeAssistant;

namespace Grubbling.Disk;

// The numbers at the top of the storage page: the disk, the writes per day, InfluxDB, the daily trend, and the entities the
// home needs that the recorder does not keep. It only reads.
public sealed class StorageSummaryReader(
    HomeAssistantClient homeAssistant,
    StorageReader reader,
    StorageHistory history,
    StorageNeeds needs)
{
    public async Task<StorageSummary> ReadAsync(CancellationToken ct = default)
    {
        var facts = await reader.ReadAsync(_ => true, ct);
        var trend = await history.ListAsync(ct);
        var notRecorded = await NotRecordedAsync(facts, ct);

        return new StorageSummary(
            Disk: facts.Disk,
            RecorderWritesPerDay: facts.Recorder.WritesPerDay,
            RecorderError: facts.Recorder.Error,
            Influx: InfluxOf(facts.Influx),
            Trend: trend,
            NotRecorded: notRecorded);
    }

    // The needed entities that are missing from the recorder's history. Null when that history could not be read, since
    // then a missing entity could just be a failed read.
    async Task<List<NotRecordedEntity>?> NotRecordedAsync(StorageFacts facts, CancellationToken ct)
    {
        if (facts.Recorder.Error is not null)
        {
            return null;
        }

        var states = await homeAssistant.GetStatesAsync(ct);
        var reasons = NeededEntities.Find(states.Select(state => state.EntityId), await needs.LoadAsync(ct));
        return StorageNotRecorded.Find(reasons, facts.Recorder.Recorded);
    }

    static InfluxSummary? InfluxOf(InfluxFacts? influx)
    {
        if (influx is null)
        {
            return null;
        }

        return new InfluxSummary(
            Database: influx.Database,
            PointsPerDay: influx.PointsPerDay,
            KeepsForever: influx.KeepsForever,
            Retention: RetentionText(influx.Retentions),
            Error: influx.Error);
    }

    // Each policy and how long it keeps data, such as "autogen: forever".
    static string RetentionText(List<InfluxRetention> policies)
    {
        var parts = new List<string>();
        foreach (var policy in policies)
        {
            var keeps = policy.KeepsForever ? "forever" : policy.Duration;
            parts.Add($"{policy.Name}: {keeps}");
        }

        return string.Join(", ", parts);
    }
}

// The storage summary. Disk is null when the disk could not be read. Trend is oldest first. NotRecorded is null when the
// recorder's history could not be read.
public sealed record StorageSummary(
    DiskSpace? Disk,
    int RecorderWritesPerDay,
    string? RecorderError,
    InfluxSummary? Influx,
    List<StorageReading> Trend,
    List<NotRecordedEntity>? NotRecorded);

public sealed record InfluxSummary(string Database, int PointsPerDay, bool KeepsForever, string Retention, string? Error);

// An entity the home needs, that the recorder does not keep. NeededBy is the reason, as the user reads it.
public sealed record NotRecordedEntity(string EntityId, string NeededBy);
