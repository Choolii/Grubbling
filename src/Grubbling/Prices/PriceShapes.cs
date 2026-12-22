using System.Text.Json;
using System.Text.Json.Serialization;

namespace Grubbling.Prices;

// The shape names the AI uses, and the parts each shape holds. There are three. A fourth shape is a decision for the
// product, not a quick addition, so a sensor that fits none of them is reported instead of forced into one.
public static class PriceShapes
{
    // Each attribute holds a list of objects, one per slot, such as HACS Nord Pool's raw_today.
    public const string ObjectList = "objectList";

    // Each hour is its own attribute, named by a pattern with the hour in it, such as Spain's PVPC price_00h.
    public const string KeyedByHour = "keyedByHour";

    // The prices come from a Home Assistant service that answers with a response, such as the official Nord Pool integration.
    public const string ServiceResponse = "serviceResponse";
}

// One attribute list per day, read in order. Today's list comes first, so it wins when two slots start at the same time.
public sealed class ObjectListShape
{
    public List<AttributeListPart> Lists { get; set; } = [];
}

public sealed class AttributeListPart
{
    public string Attribute { get; set; } = string.Empty;

    public SlotFields Fields { get; set; } = new();
}

// The patterns name the attribute of each hour. "{HH}" is replaced by the two-digit local hour, such as "07".
// The tomorrow pattern is optional, for sensors that publish tomorrow's hours later.
public sealed class KeyedByHourShape
{
    public string TodayPattern { get; set; } = string.Empty;

    public string? TomorrowPattern { get; set; }
}

public sealed class ServiceResponseShape
{
    public string Domain { get; set; } = string.Empty;

    public string Service { get; set; } = string.Empty;

    // Text values may hold {date} (the local day as yyyy-MM-dd) and {config_entry} (the price sensor's config entry id).
    public Dictionary<string, JsonElement> Data { get; set; } = new();

    // The way down to the list in the answer, one name per step. Empty when the answer is the list itself.
    public List<string> Path { get; set; } = [];

    public SlotFields Fields { get; set; } = new();
}

// Where one slot's values sit inside an object: its start, its end or its length, and its price.
public sealed class SlotFields
{
    public string StartField { get; set; } = string.Empty;

    // Blank when the slot has no end field. Then SlotMinutes gives how long each slot lasts.
    public string? EndField { get; set; }

    public string PriceField { get; set; } = string.Empty;

    public int SlotMinutes { get; set; }

    [JsonIgnore]
    public bool HasEndField => !string.IsNullOrWhiteSpace(EndField);
}
