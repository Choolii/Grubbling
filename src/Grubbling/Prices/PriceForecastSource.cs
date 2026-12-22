using System.Text.RegularExpressions;

namespace Grubbling.Prices;

// Where a price forecast for the coming days comes from, as plain data: an address and the names of the fields to read.
// A forecast is a guess, not a price. The day plan reads it only to see whether the coming days look cheaper or dearer
// than today, never to pick exact hours. Another forecast service needs no new code, only other values here.
public sealed class PriceForecastSource
{
    // The price area, such as SE3. It goes into the address in place of {zone}.
    public string Zone { get; set; } = string.Empty;

    // The address of the forecast. {zone} is replaced by Zone.
    public string Address { get; set; } = string.Empty;

    // The list of points in the answer. Each point is one time slot.
    public string PointsField { get; set; } = string.Empty;

    public string StartField { get; set; } = string.Empty;

    // The forecast's most likely price for the slot.
    public string PriceField { get; set; } = string.Empty;

    // The low and high end of the forecast's likely range. Null when the service gives no range.
    public string? LowField { get; set; }

    public string? HighField { get; set; }

    // The unit of the forecast's numbers, such as öre/kWh. It may differ from the price sensor's unit, which is why the
    // day plan compares forecast days only with the forecast's own today.
    public string? Unit { get; set; }

    // The name of the service, shown to the user and credited.
    public string Name { get; set; } = string.Empty;

    // A zone goes into the address, so only letters and digits are allowed. "$" would also accept a newline at the end,
    // so the pattern ends with \z.
    static readonly Regex ZonePattern = new("^[A-Z0-9]{1,8}\\z");

    public static bool IsValidZone(string? zone)
    {
        return zone is not null && ZonePattern.IsMatch(zone);
    }

    // The areas SpotNord forecasts: Sweden, Norway, Finland and Denmark. The Settings page offers these.
    public static readonly string[] SpotNordZones =
        ["SE1", "SE2", "SE3", "SE4", "NO1", "NO2", "NO3", "NO4", "NO5", "FI", "DK1", "DK2"];

    // SpotNord forecasts the Nordic day-ahead prices five days ahead in 15-minute slots, with a P10–P90 range. It needs
    // no account or key.
    public static PriceForecastSource SpotNord(string zone)
    {
        return new PriceForecastSource
        {
            Zone = zone,
            Address = "https://spotnord.com/api/v1/forecast/{zone}",
            PointsField = "points",
            StartField = "start",
            PriceField = "priceOre",
            LowField = "lowOre",
            HighField = "highOre",
            Unit = "öre/kWh",
            Name = "SpotNord"
        };
    }

    // Common price integrations include the bidding area in their entity id, for example
    // sensor.nordpool_kwh_se3. Use it only when it is a complete id segment: "se3" must
    // not accidentally match part of an unrelated word.
    public static PriceForecastSource? InferSpotNordFromSensor(string? sensorEntityId)
    {
        if (string.IsNullOrWhiteSpace(sensorEntityId))
        {
            return null;
        }

        foreach (var zone in SpotNordZones)
        {
            var pattern = $"(?:^|[^A-Z0-9]){Regex.Escape(zone)}(?:$|[^A-Z0-9])";
            if (Regex.IsMatch(sensorEntityId, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            {
                return SpotNord(zone);
            }
        }

        return null;
    }

    public string AddressForZone()
    {
        return Address.Replace("{zone}", Zone, StringComparison.Ordinal);
    }
}
