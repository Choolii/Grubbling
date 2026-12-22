namespace Grubbling.Prices;

// A price recipe is plain data that says where a price sensor keeps its prices and how to read them. The AI writes it
// once, code proves it, and code reads it on every pass after that. The AI never writes code. A recipe is always one of
// the shapes in PriceShapes, so a new integration needs no new code, only a recipe that fits an existing shape.
public sealed class PriceRecipe
{
    // One of PriceShapes. Only the part of the recipe named by this shape is read.
    public string Shape { get; set; } = string.Empty;

    // One plain sentence for the user, such as "Today's and tomorrow's prices from the attributes raw_today and raw_tomorrow."
    public string Description { get; set; } = string.Empty;

    // The text shown next to a price, such as SEK/kWh. Null means the sensor's own unit is shown.
    public string? Unit { get; set; }

    // Multiplies each price. 0.001 turns prices per MWh into prices per kWh. 1 when nothing needs converting.
    public decimal Factor { get; set; } = 1m;

    public ObjectListShape? ObjectList { get; set; }

    public KeyedByHourShape? KeyedByHour { get; set; }

    public ServiceResponseShape? ServiceResponse { get; set; }

    // The attribute names the sensor had when this recipe was learned. Code fills it in, not the AI. Some sensors add
    // tomorrow's prices as new attributes in the evening, so a new name is the sign to learn the sensor again
    // (see PriceSelfHealer). Null for a recipe learned before this was kept, and for the default recipe.
    public List<string>? SeenAttributes { get; set; }

    // The recipe for a home that has a price sensor but no recipe of its own. It is today's format, the HACS Nord Pool
    // sensor, so homes set up before recipes existed keep working without learning their sensor again. It is data, not a
    // branch: the same readers read it as any other recipe. Call sites use: home.PriceRecipe ?? PriceRecipe.Default().
    public static PriceRecipe Default()
    {
        return new PriceRecipe
        {
            Shape = PriceShapes.ObjectList,
            Description = "Today's and tomorrow's prices from the attributes raw_today and raw_tomorrow.",
            Factor = 1m,
            ObjectList = new ObjectListShape
            {
                Lists =
                [
                    new AttributeListPart { Attribute = "raw_today", Fields = HourFields() },
                    new AttributeListPart { Attribute = "raw_tomorrow", Fields = HourFields() }
                ]
            }
        };
    }

    // Each entry has a start, an end and a value.
    static SlotFields HourFields()
    {
        return new SlotFields { StartField = "start", EndField = "end", PriceField = "value", SlotMinutes = 60 };
    }
}
