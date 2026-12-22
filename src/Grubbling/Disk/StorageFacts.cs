using System.Text.Json.Serialization;

namespace Grubbling.Disk;

// What fills the disk, as plain numbers. Code only measures. The AI reads the facts, weighs them against what the user
// told the home's memory (such as "I want to keep voltage"), and says what could be turned off.
public sealed class StorageFacts
{
    // Null when the disk could not be read, such as when the data folder does not exist yet.
    public DiskSpace? Disk { get; set; }

    public RecorderFacts Recorder { get; set; } = new();

    // Null when no InfluxDB is set up in the add-on options.
    public InfluxFacts? Influx { get; set; }
}

public sealed record DiskSpace(double TotalGb, double FreeGb, double UsedPercent);

// The Home Assistant recorder: rows written per day, and the entities that write the most.
public sealed class RecorderFacts
{
    // Null when the history was read. Otherwise why it could not be, such as the recorder being off.
    public string? Error { get; set; }

    public int WritesPerDay { get; set; }

    public List<EntityWrites> TopWriters { get; set; } = [];

    // Rows per day of every entity that wrote, not only the top writers. The storage table reads it. The AI gets the
    // top writers instead, so these are left out of its answer.
    [JsonIgnore]
    public Dictionary<string, int> WritesByEntity { get; set; } = new(StringComparer.Ordinal);

    // Every entity the recorder's history named in the window, even one that did not change. An entity that the
    // recorder leaves out never appears here, so a needed one missing from this set is not being recorded.
    [JsonIgnore]
    public HashSet<string> Recorded { get; set; } = new(StringComparer.Ordinal);
}

public sealed class InfluxFacts
{
    public string? Error { get; set; }

    public string Database { get; set; } = string.Empty;

    public List<InfluxRetention> Retentions { get; set; } = [];

    // True when the default policy never deletes anything, so the database grows for ever.
    public bool KeepsForever { get; set; }

    public int PointsPerDay { get; set; }

    public List<EntityWrites> TopWriters { get; set; } = [];

    // Points per day of every entity, not only the top writers. The storage table reads it.
    [JsonIgnore]
    public Dictionary<string, int> PointsByEntity { get; set; } = new(StringComparer.Ordinal);
}

// One entity and how much it writes. Kind is its device class, such as "voltage", or its domain when it has none.
public sealed record EntityWrites(string EntityId, string Kind, int PerDay, double Percent);
