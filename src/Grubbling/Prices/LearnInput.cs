using System.Text.Json;
using Grubbling.HomeAssistant;

namespace Grubbling.Prices;

// The text the AI reads about one price sensor, as JSON. A long list is cut to its first items, with a note of its real
// length, so a sensor with a year of prices does not fill the prompt. The services are added only when the sensor has no
// list of its own, because then they are the only place its prices can come from.
public static class LearnInput
{
    const int ShownItems = 3;

    public static string Build(EntityState sensor, TimeZoneInfo zone, SensorServices services)
    {
        var notes = new List<string>();
        var attributes = new Dictionary<string, object?>();
        foreach (var (name, value) in sensor.Attributes)
        {
            attributes[name] = TrimValue(name, value, notes);
        }

        var input = new Dictionary<string, object?>
        {
            ["entityId"] = sensor.EntityId,
            ["state"] = sensor.State,
            ["timeZone"] = zone.Id,
            ["attributes"] = attributes,
            ["notes"] = notes
        };

        if (!HasList(sensor))
        {
            input["integration"] = IntegrationOf(services);
        }

        return JsonSerializer.Serialize(input);
    }

    // A list longer than ShownItems keeps its first items. The note tells the AI how long the whole list is.
    static object TrimValue(string name, JsonElement value, List<string> notes)
    {
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() <= ShownItems)
        {
            return value;
        }

        notes.Add($"{name} has {value.GetArrayLength()} items in total. Only the first {ShownItems} are shown.");
        return value.EnumerateArray().Take(ShownItems).ToList();
    }

    // Any attribute that is a list counts, even an empty one, because a price list is often empty before it is published.
    static bool HasList(EntityState sensor)
    {
        return sensor.Attributes.Values.Any(value => value.ValueKind == JsonValueKind.Array);
    }

    static object IntegrationOf(SensorServices services)
    {
        return new
        {
            domain = services.Domain,
            responseServices = services.Services.Select(service => new
            {
                service = $"{services.Domain}.{service.Name}",
                fields = JsonSerializer.Deserialize<JsonElement>(service.FieldsJson)
            }).ToList()
        };
    }
}
