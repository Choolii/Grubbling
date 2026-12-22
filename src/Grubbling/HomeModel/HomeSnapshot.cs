namespace Grubbling.HomeModel;

// The whole home at one moment: what the UI shows and what the AI reads.
public sealed record HomeSnapshot
{
    public List<HomeRoom> Rooms { get; init; } = [];

    public List<HomeDevice> Unassigned { get; init; } = [];

    public List<MemoryNote> Notes { get; init; } = [];

    public List<Handbook> Handbooks { get; init; } = [];

    public string? PriceSensorEntityId { get; init; }

    // Sensors that look like they hold prices, sorted by entity id. The Settings page offers them for the price sensor.
    public List<string> PriceSensorCandidates { get; init; } = [];

    // Offered only while the user has not picked a price sensor.
    public string? SuggestedPriceSensorEntityId { get; init; }

    // The Settings checkbox that allows learning to read the integration's documentation online.
    public bool AllowOnlineLookup { get; init; }

    // The price area of the price forecast, such as SE3, and the service it comes from. Null while the forecast is off.
    public string? PriceForecastZone { get; init; }

    public string? PriceForecastName { get; init; }

    // The areas the Settings page offers for the forecast.
    public string[] PriceForecastZones { get; init; } = [];

    public EnergySettings Energy { get; init; } = new();
}
