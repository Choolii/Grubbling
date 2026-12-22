using Grubbling.Agents;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;

namespace Grubbling.Disk;

// One row per entity for the storage table: its kind, room and device, what it writes, and whether the home needs it.
// It only reads. Each number is null when it is not known, such as the recorder's history when the recorder could not be read.
public sealed class StorageRows(HomeAssistantClient homeAssistant, StorageReader reader, StorageNeeds needs)
{
    public async Task<List<StorageRow>> ListAsync(CancellationToken ct = default)
    {
        var states = await homeAssistant.GetStatesAsync(ct);
        var facts = await reader.ReadAsync(_ => true, ct);
        var registry = await homeAssistant.GetEntityRegistryAsync(states.Select(state => state.Domain), ct);
        var reasons = NeededEntities.Find(states.Select(state => state.EntityId), await needs.LoadAsync(ct));

        var rows = new List<StorageRow>();
        foreach (var state in states)
        {
            rows.Add(RowOf(state, facts, registry, reasons));
        }

        return rows;
    }

    static StorageRow RowOf(
        EntityState state,
        StorageFacts facts,
        Dictionary<string, EntityRegistryLine> registry,
        Dictionary<string, string> reasons)
    {
        var entityId = state.EntityId;
        var place = registry.GetValueOrDefault(entityId);

        return new StorageRow(
            EntityId: entityId,
            State: state.State,
            Kind: HomeOverview.ReadText(state, "device_class") ?? state.Domain,
            Area: place?.Area,
            Device: place?.DeviceName,
            RecorderPerDay: RecorderPerDayOf(facts.Recorder, entityId),
            InfluxPerDay: InfluxPerDayOf(facts.Influx, entityId),
            NeededBy: reasons.GetValueOrDefault(entityId),
            Recorded: RecordedOf(facts.Recorder, entityId));
    }

    // Null when the recorder could not be read, so the table does not show a quiet recorder for an unknown one.
    static int? RecorderPerDayOf(RecorderFacts recorder, string entityId)
    {
        if (recorder.Error is not null)
        {
            return null;
        }

        return recorder.WritesByEntity.GetValueOrDefault(entityId);
    }

    // Null when InfluxDB is not set up or could not be read.
    static int? InfluxPerDayOf(InfluxFacts? influx, string entityId)
    {
        if (influx is null || influx.Error is not null)
        {
            return null;
        }

        return influx.PointsByEntity.GetValueOrDefault(entityId);
    }

    // Null when the recorder's history could not be read, so nothing is known about whether it is recorded.
    static bool? RecordedOf(RecorderFacts recorder, string entityId)
    {
        if (recorder.Error is not null)
        {
            return null;
        }

        return recorder.Recorded.Contains(entityId);
    }
}

// One entity in the storage table. NeededBy is the reason the home needs it, or null. Recorded says whether the recorder
// writes its history.
public sealed record StorageRow(
    string EntityId,
    string State,
    string Kind,
    string? Area,
    string? Device,
    int? RecorderPerDay,
    int? InfluxPerDay,
    string? NeededBy,
    bool? Recorded);
