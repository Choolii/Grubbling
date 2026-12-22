using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Grubbling.Automations;

// A stable hash of an automation's config. The same config always gives the same hash: keys are written in sorted order,
// and numbers are written as numbers, so 20.50 and 20.5 are the same value. Only the id is left out, because Home Assistant
// adds it. Every other top-level key counts, including keys a person added by hand, so an added key shows up as a change.
// Both the config Grubbling sends and the one Home Assistant returns go through here, so they compare equal.
public static class AutomationFingerprint
{
    const string IdKey = "id";

    public static string Of(JsonObject config)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            foreach (var key in config.Select(pair => pair.Key).Where(key => key != IdKey).Order(StringComparer.Ordinal))
            {
                writer.WritePropertyName(key);
                WriteSorted(writer, config[key]);
            }

            writer.WriteEndObject();
        }

        return Convert.ToHexString(SHA256.HashData(stream.ToArray()));
    }

    // Writes a node with every object's keys sorted, and every number as a double, so the text does not depend on how the
    // number was written. A null node is written as null.
    static void WriteSorted(Utf8JsonWriter writer, JsonNode? node)
    {
        switch (node)
        {
            case null:
                writer.WriteNullValue();
                return;

            case JsonObject item:
                writer.WriteStartObject();
                foreach (var key in item.Select(pair => pair.Key).Order(StringComparer.Ordinal))
                {
                    writer.WritePropertyName(key);
                    WriteSorted(writer, item[key]);
                }

                writer.WriteEndObject();
                return;

            case JsonArray items:
                writer.WriteStartArray();
                foreach (var entry in items)
                {
                    WriteSorted(writer, entry);
                }

                writer.WriteEndArray();
                return;

            case JsonValue value when value.GetValueKind() == JsonValueKind.Number:
                // Read through the JSON text: a number built in code as an int cannot be read as a double directly,
                // and a number from Home Assistant can. Both end up as the same double, so 2 and 2.0 match.
                writer.WriteNumberValue(double.Parse(value.ToJsonString(), CultureInfo.InvariantCulture));
                return;

            default:
                node.WriteTo(writer);
                return;
        }
    }
}
