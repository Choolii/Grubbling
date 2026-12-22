using Grubbling.Prices;

namespace Grubbling.HomeModel;

// Everything Grubbling saves about the home. Devices themselves live in Home Assistant.
public sealed class HomeData
{
    public List<DeviceProfile> Devices { get; set; } = [];

    public List<MemoryNote> Notes { get; set; } = [];

    // Things that work together as one, and what to keep in mind about them (see Handbook).
    public List<Handbook> Handbooks { get; set; } = [];

    // The sensor with electricity prices, such as a Nordpool sensor.
    public string? PriceSensorEntityId { get; set; }

    // The recipe that reads the price sensor. Null means the default recipe, for homes set up before recipes existed.
    public PriceRecipe? PriceRecipe { get; set; }

    // The recipe that was replaced when Grubbling learned the sensor again. Kept for reference only.
    public PriceRecipe? PreviousRecipe { get; set; }

    // Lets learning a price sensor read the public documentation of its integration, when the data alone is not enough.
    // Off until the user turns it on in Settings.
    public bool AllowOnlineLookup { get; set; }

    // Where the price forecast for the coming days comes from. Null means none: the forecast is read online, so it stays
    // off until the user picks a price area in Settings.
    public PriceForecastSource? PriceForecast { get; set; }

    // VAT and fees on top of the sensor's price.
    public EnergySettings Energy { get; set; } = new();
}
