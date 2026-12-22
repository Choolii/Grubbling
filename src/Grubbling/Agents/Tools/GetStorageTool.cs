using System.Text.Json;
using Grubbling.Disk;
using Grubbling.HomeAssistant;

namespace Grubbling.Agents;

// What fills the disk: free space, the recorder's rows per day and InfluxDB's points per day, with the entities that
// write the most. Only entities in the scope are named, and each one says whether the home needs it. The totals count the
// whole home. Nothing is changed or deleted.
public sealed class GetStorageTool(StorageReader reader, HomeAssistantClient homeAssistant, StorageNeeds needs) : IAgentTool
{
    public const string ToolName = "get_storage";

    // The ways to save space, so the AI can say exactly what the user does. Grubbling does none of them itself.
    static readonly string[] WaysToSave =
    [
        "Disable an entity the home does not need, under Settings → Entities. It stops writing anywhere.",
        "Leave an entity out of the recorder with recorder: exclude: entities: in configuration.yaml.",
        "Keep fewer days of history with recorder: purge_keep_days: in configuration.yaml (the default is 10).",
        "Leave an entity out of InfluxDB with influxdb: exclude: entities: in configuration.yaml.",
        "Keep InfluxDB for less time: ALTER RETENTION POLICY \"<policy>\" ON \"<database>\" DURATION 365d. This deletes older data."
    ];

    public string Name => ToolName;

    public string Description => "Get what fills the disk: free space, the entities that write the most to the recorder and to InfluxDB, and the needed entities the recorder does not keep.";

    public string Level => AgentToolLevels.Read;

    public JsonElement Parameters { get; } = AgentSchema.Parse("""{ "type": "object", "properties": {} }""");

    public async Task<string> RunAsync(JsonElement arguments, AgentToolContext context, CancellationToken ct)
    {
        var facts = await reader.ReadAsync(context.Covers, ct);
        var reasons = await NeededReasonsAsync(context, ct);

        return AgentAnswer.Json(new
        {
            measuredOverHours = StorageReader.WindowHours,
            disk = facts.Disk,
            recorder = RecorderView(facts.Recorder, reasons),
            influx = InfluxView(facts.Influx, reasons),
            notRecorded = NotRecordedOf(facts, reasons),
            waysToSave = WaysToSave
        });
    }

    // The reason the home needs each entity the agent may see, read once for the answer. An entity it may not see is left out.
    async Task<Dictionary<string, string>> NeededReasonsAsync(AgentToolContext context, CancellationToken ct)
    {
        var visible = new List<string>();
        foreach (var state in await homeAssistant.GetStatesAsync(ct))
        {
            if (context.Covers(state.EntityId))
            {
                visible.Add(state.EntityId);
            }
        }

        return NeededEntities.Find(visible, await needs.LoadAsync(ct));
    }

    static object RecorderView(RecorderFacts recorder, Dictionary<string, string> reasons)
    {
        return new
        {
            recorder.Error,
            recorder.WritesPerDay,
            topWriters = WritersOf(recorder.TopWriters, reasons)
        };
    }

    static object? InfluxView(InfluxFacts? influx, Dictionary<string, string> reasons)
    {
        if (influx is null)
        {
            return null;
        }

        return new
        {
            influx.Error,
            influx.Database,
            influx.Retentions,
            influx.KeepsForever,
            influx.PointsPerDay,
            topWriters = WritersOf(influx.TopWriters, reasons)
        };
    }

    // Null when the recorder's history could not be read, so a missing entity is not told apart from a failed read.
    static List<NotRecordedEntity>? NotRecordedOf(StorageFacts facts, Dictionary<string, string> reasons)
    {
        if (facts.Recorder.Error is not null)
        {
            return null;
        }

        return StorageNotRecorded.Find(reasons, facts.Recorder.Recorded);
    }

    static List<WriterView> WritersOf(List<EntityWrites> writers, Dictionary<string, string> reasons)
    {
        var views = new List<WriterView>();
        foreach (var writer in writers)
        {
            var neededBy = reasons.GetValueOrDefault(writer.EntityId);
            views.Add(new WriterView(writer.EntityId, writer.Kind, writer.PerDay, writer.Percent, neededBy));
        }

        return views;
    }

    // One entity that writes a lot. NeededBy is the reason the home needs it, or null when nothing does.
    public sealed record WriterView(string EntityId, string Kind, int PerDay, double Percent, string? NeededBy);
}
