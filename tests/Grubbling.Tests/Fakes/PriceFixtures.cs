using System.Text.Json;
using Grubbling.HomeAssistant;
using Grubbling.Planner;
using Grubbling.Prices;

namespace Grubbling.Tests.Fakes;

// Shared fixtures for the price tests: a sensor in Stockholm, recipes built from plain data, and the replies the AI would write.
public static class PriceFixtures
{
    // 2026-11-06 is a Friday. In Stockholm the clocks went back on 2026-10-25 and go forward on 2026-03-29, both Sundays.
    public static readonly TimeZoneInfo Stockholm = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");

    public static readonly DateOnly Friday = new(2026, 11, 6);

    // Midnight on Friday in Stockholm is 23:00 UTC on Thursday.
    public static readonly DateTimeOffset FridayStartUtc = new(2026, 11, 5, 23, 0, 0, TimeSpan.Zero);

    public static EntityState Sensor(string attributesJson, string state = "0.42")
    {
        var attributes = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(attributesJson) ?? [];
        return new EntityState { EntityId = "sensor.prices", State = state, Attributes = attributes };
    }

    public static PriceList Read(PriceRecipe recipe, EntityState sensor, DateOnly? day = null)
    {
        return PriceRecipeReader.Read(recipe, new PriceInputs(sensor, null, null), Stockholm, day ?? Friday);
    }

    public static PriceRecipe ListRecipe(params AttributeListPart[] lists)
    {
        return new PriceRecipe
        {
            Shape = PriceShapes.ObjectList,
            Description = "Prices from the attribute lists.",
            Factor = 1m,
            ObjectList = new ObjectListShape { Lists = lists.ToList() }
        };
    }

    public static AttributeListPart ListPart(string attribute, string start, string? end, string price, int slotMinutes = 60)
    {
        return new AttributeListPart
        {
            Attribute = attribute,
            Fields = new SlotFields { StartField = start, EndField = end, PriceField = price, SlotMinutes = slotMinutes }
        };
    }

    // One price per hour from Friday midnight, in the unit of the list, as a price list the proof can check.
    public static PriceList Hourly(params decimal[] prices)
    {
        return new PriceList(HourlySlots(FridayStartUtc, prices, 60), "SEK/kWh");
    }

    public static List<PriceSlot> HourlySlots(DateTimeOffset startUtc, IEnumerable<decimal> prices, int minutes)
    {
        var slots = new List<PriceSlot>();
        var index = 0;
        foreach (var price in prices)
        {
            var start = startUtc.AddMinutes(index * minutes);
            slots.Add(new PriceSlot(start, start.AddMinutes(minutes), price));
            index++;
        }

        return slots;
    }

    public static JsonElement Json(string json)
    {
        return JsonSerializer.Deserialize<JsonElement>(json);
    }
}

// The replies the AI would write for the learner. Each one is valid unless its name or its text says otherwise.
public static class LearnReplies
{
    // Today's and tomorrow's lists in the HACS Nord Pool format, with the factor given.
    public static string Lists(string factor) => ListsTemplate.Replace("FACTOR", factor);

    const string ListsTemplate = """
        {"shape":"objectList","description":"Today's and tomorrow's prices from raw_today and raw_tomorrow.","unit":"SEK/kWh","factor":FACTOR,"objectList":{"lists":[{"attribute":"raw_today","fields":{"startField":"start","endField":"end","priceField":"value","slotMinutes":60}},{"attribute":"raw_tomorrow","fields":{"startField":"start","endField":"end","priceField":"value","slotMinutes":60}}]}}
        """;

    // The official Nord Pool service, for the area SE3. The factor turns the service's MWh into kWh.
    public const string NordPoolService = """
        {"shape":"serviceResponse","description":"Today's and tomorrow's prices for SE3 from the Nord Pool service.","unit":"SEK/kWh","factor":0.001,"serviceResponse":{"domain":"nordpool","service":"get_prices_for_date","data":{"config_entry":"{config_entry}","date":"{date}","areas":["SE3"]},"path":["SE3"],"fields":{"startField":"start","endField":"end","priceField":"price","slotMinutes":60}}}
        """;

    // A service that the sensor's integration does not offer. The proof must refuse it.
    public const string OtherService = """
        {"shape":"serviceResponse","description":"Turns a light on.","factor":1,"serviceResponse":{"domain":"light","service":"turn_on","data":{},"path":[],"fields":{"startField":"start","endField":"end","priceField":"price","slotMinutes":60}}}
        """;
}
