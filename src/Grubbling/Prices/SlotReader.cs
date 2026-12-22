using System.Text.Json;
using Grubbling.Planner;

namespace Grubbling.Prices;

// Reads slots from JSON objects, using the field names of a recipe. Every shape that lists slots uses this, so an entry
// is judged the same way whatever integration it came from.
public static class SlotReader
{
    // Every usable entry of a JSON array, in order. Anything else in the array is skipped, so one broken hour does not
    // stop the planner from using the rest.
    public static List<PriceSlot> ReadAll(JsonElement list, SlotFields fields, TimeZoneInfo zone)
    {
        var slots = new List<PriceSlot>();
        if (list.ValueKind != JsonValueKind.Array)
        {
            return slots;
        }

        foreach (var item in list.EnumerateArray())
        {
            var slot = ReadSlot(item, fields, zone);
            if (slot is not null)
            {
                slots.Add(slot);
            }
        }

        return slots;
    }

    // Null when the entry is not an object, has no usable start, end or length, or no number for the price.
    static PriceSlot? ReadSlot(JsonElement item, SlotFields fields, TimeZoneInfo zone)
    {
        if (item.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var start = ReadTime(item, fields.StartField, zone);
        if (start is null)
        {
            return null;
        }

        var end = ReadEnd(item, fields, start.Value, zone);
        if (end is null || end <= start)
        {
            return null;
        }

        var price = ReadPrice(item, fields.PriceField);
        if (price is null)
        {
            return null;
        }

        return new PriceSlot(start.Value, end.Value, price.Value);
    }

    // With an end field, the end is read from it. Without one, the slot lasts SlotMinutes.
    static DateTimeOffset? ReadEnd(JsonElement item, SlotFields fields, DateTimeOffset start, TimeZoneInfo zone)
    {
        if (!fields.HasEndField)
        {
            return start.AddMinutes(fields.SlotMinutes);
        }

        return ReadTime(item, fields.EndField ?? string.Empty, zone);
    }

    static DateTimeOffset? ReadTime(JsonElement item, string name, TimeZoneInfo zone)
    {
        // TryGetProperty on a missing name is false, not an error. Only a string can hold a time.
        if (string.IsNullOrWhiteSpace(name) || !item.TryGetProperty(name, out var value))
        {
            return null;
        }

        if (value.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        return PriceTime.Parse(value.GetString() ?? string.Empty, zone);
    }

    // A null price is not a number, so the entry is skipped like any other bad one.
    static decimal? ReadPrice(JsonElement item, string name)
    {
        if (string.IsNullOrWhiteSpace(name) || !item.TryGetProperty(name, out var value))
        {
            return null;
        }

        if (value.ValueKind != JsonValueKind.Number)
        {
            return null;
        }

        return value.TryGetDecimal(out var price) ? price : null;
    }
}
