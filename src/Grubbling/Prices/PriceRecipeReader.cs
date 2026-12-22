using System.Globalization;
using System.Text.Json;
using Grubbling.HomeAssistant;
using Grubbling.Planner;

namespace Grubbling.Prices;

// Reads prices with a recipe. The three shapes are read here, one method each. The factor and the unit are applied at the
// end, and the result is sorted. It does no I/O, so every shape can be tested with fixtures.
// Reading never throws. An entry that cannot be used is skipped.
public static class PriceRecipeReader
{
    const string HourPlaceholder = "{HH}";

    static readonly TimeSpan HourLength = TimeSpan.FromHours(1);

    public static PriceList Read(PriceRecipe recipe, PriceInputs inputs, TimeZoneInfo zone, DateOnly today)
    {
        var slots = ReadSlots(recipe, inputs, zone, today)
            .Select(slot => slot with { Price = slot.Price * recipe.Factor })
            .ToList();

        // Sorting is stable, so when two entries start at the same time, the one read first (from today) is kept.
        var sorted = slots
            .OrderBy(slot => slot.StartUtc)
            .DistinctBy(slot => slot.StartUtc)
            .ToList();

        return new PriceList(sorted, UnitOf(recipe, inputs.Sensor), inputs.ReadFailed);
    }

    static List<PriceSlot> ReadSlots(PriceRecipe recipe, PriceInputs inputs, TimeZoneInfo zone, DateOnly today)
    {
        return recipe.Shape switch
        {
            PriceShapes.ObjectList => ReadObjectLists(recipe.ObjectList, inputs.Sensor, zone),
            PriceShapes.KeyedByHour => ReadKeyedHours(recipe.KeyedByHour, inputs.Sensor, zone, today),
            PriceShapes.ServiceResponse => ReadServiceAnswers(recipe.ServiceResponse, inputs, zone),
            _ => new List<PriceSlot>()
        };
    }

    // One attribute per list, read in order. A missing attribute gives no slots.
    static List<PriceSlot> ReadObjectLists(ObjectListShape? shape, EntityState? sensor, TimeZoneInfo zone)
    {
        var slots = new List<PriceSlot>();
        if (shape is null || sensor is null)
        {
            return slots;
        }

        foreach (var part in shape.Lists)
        {
            if (sensor.Attributes.TryGetValue(part.Attribute, out var list))
            {
                slots.AddRange(SlotReader.ReadAll(list, part.Fields, zone));
            }
        }

        return slots;
    }

    // One attribute per local hour, such as Spain's PVPC price_00h. Each hour is one slot, one hour long.
    // On the day the clocks go forward, 02:00 does not exist, so that hour has no slot and the day has 23 hours.
    // On the day they go back, 02:00 happens twice but its attribute can name it only once. It is read at its first
    // (summer time) occurrence, so that day has 24 slots and the second 02:00 has no price of its own.
    static List<PriceSlot> ReadKeyedHours(KeyedByHourShape? shape, EntityState? sensor, TimeZoneInfo zone, DateOnly today)
    {
        var slots = new List<PriceSlot>();
        if (shape is null || sensor is null)
        {
            return slots;
        }

        AddHours(slots, sensor, shape.TodayPattern, today, zone);
        if (!string.IsNullOrWhiteSpace(shape.TomorrowPattern))
        {
            AddHours(slots, sensor, shape.TomorrowPattern, today.AddDays(1), zone);
        }

        return slots;
    }

    static void AddHours(List<PriceSlot> slots, EntityState sensor, string pattern, DateOnly day, TimeZoneInfo zone)
    {
        for (var hour = 0; hour < 24; hour++)
        {
            var price = ReadHourPrice(sensor, pattern, hour);
            if (price is null)
            {
                continue;
            }

            var start = PriceTime.LocalToUtc(zone, day.ToDateTime(new TimeOnly(hour, 0)));
            if (start is null)
            {
                continue;
            }

            slots.Add(new PriceSlot(start.Value, start.Value + HourLength, price.Value));
        }
    }

    static decimal? ReadHourPrice(EntityState sensor, string pattern, int hour)
    {
        var name = pattern.Replace(HourPlaceholder, hour.ToString("00", CultureInfo.InvariantCulture), StringComparison.Ordinal);
        if (!sensor.Attributes.TryGetValue(name, out var value) || value.ValueKind != JsonValueKind.Number)
        {
            return null;
        }

        return value.TryGetDecimal(out var price) ? price : null;
    }

    // The answers for today and tomorrow, each a map from area to a list. The path names the list in each answer.
    static List<PriceSlot> ReadServiceAnswers(ServiceResponseShape? shape, PriceInputs inputs, TimeZoneInfo zone)
    {
        var slots = new List<PriceSlot>();
        if (shape is null)
        {
            return slots;
        }

        foreach (var answer in new[] { inputs.TodayAnswer, inputs.TomorrowAnswer })
        {
            var list = answer is null ? null : FindList(answer.Value, shape.Path);
            if (list is not null)
            {
                slots.AddRange(SlotReader.ReadAll(list.Value, shape.Fields, zone));
            }
        }

        return slots;
    }

    // Walks the path one name at a time. Null when a name is missing or the value on the way is not an object.
    static JsonElement? FindList(JsonElement answer, List<string> path)
    {
        var current = answer;
        foreach (var name in path)
        {
            if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(name, out var next))
            {
                return null;
            }

            current = next;
        }

        return current;
    }

    // The recipe's unit wins. Without one, the sensor's own unit is shown, as it was before recipes existed.
    static string? UnitOf(PriceRecipe recipe, EntityState? sensor)
    {
        if (!string.IsNullOrWhiteSpace(recipe.Unit))
        {
            return recipe.Unit;
        }

        return sensor is null ? null : SensorUnit(sensor);
    }

    // unit_of_measurement wins over currency when both are set.
    static string? SensorUnit(EntityState sensor)
    {
        return ReadText(sensor, "unit_of_measurement") ?? ReadText(sensor, "currency");
    }

    static string? ReadText(EntityState sensor, string name)
    {
        if (!sensor.Attributes.TryGetValue(name, out var value) || value.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var text = value.GetString();
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }
}
