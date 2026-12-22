using System.Text.Json;
using System.Text.Json.Serialization;

namespace Grubbling.HomeAssistant;

public sealed record EntityState
{
    [JsonPropertyName("entity_id")]
    public string EntityId { get; init; } = string.Empty;

    [JsonPropertyName("state")]
    public string State { get; init; } = string.Empty;

    // Attribute values differ per entity, so they stay as raw JSON until someone needs them.
    [JsonPropertyName("attributes")]
    public Dictionary<string, JsonElement> Attributes { get; init; } = new();

    [JsonPropertyName("last_changed")]
    public DateTimeOffset LastChanged { get; init; }

    // Home Assistant moves this on every change, attributes included. last_changed moves only when the state text does.
    [JsonPropertyName("last_updated")]
    public DateTimeOffset LastUpdated { get; init; }

    // When the newest change happened, whichever kind it was.
    public DateTimeOffset LastTouched => LastUpdated > LastChanged ? LastUpdated : LastChanged;

    // Home Assistant moves this every time the device reports, even with the same value. Older versions do not send it.
    [JsonPropertyName("last_reported")]
    public DateTimeOffset LastReported { get; init; }

    // When Home Assistant last heard from the device at all, so a steady sensor is not taken for a silent one.
    public DateTimeOffset LastSeen => LastReported > LastTouched ? LastReported : LastTouched;

    // "light.kitchen" -> "light"
    public string Domain
    {
        get
        {
            var dot = EntityId.IndexOf('.');
            if (dot < 0)
            {
                return EntityId;
            }

            return EntityId[..dot];
        }
    }
}
