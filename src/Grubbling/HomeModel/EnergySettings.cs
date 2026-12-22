namespace Grubbling.HomeModel;

// What the user told Grubbling about paying for electricity, on top of the price sensor. The defaults change nothing, so a
// home that never opened the settings is planned from the sensor's prices alone.
public sealed record EnergySettings
{
    // VAT in percent, added to the sensor's price. 0 when the sensor's price already includes it.
    public decimal VatPercent { get; init; }

    // Grid fee, energy tax and the supplier's markup, per kWh and with VAT, in the same unit as the sensor's price.
    public decimal FeePerKwh { get; init; }

    // An extra grid fee on weekdays between two local times, for homes with a time-of-use tariff.
    public decimal DayFeePerKwh { get; init; }

    public string DayFeeFrom { get; init; } = "06:00";

    public string DayFeeTo { get; init; } = "22:00";

    // The most the goals' devices may draw together, in kW. Null for no limit. It keeps goals apart to hold down a power
    // tariff. It is not a fuse: Grubbling does not measure what the rest of the home uses.
    public decimal? MaxPowerKw { get; init; }

    // Counts the Energy dashboard's solar forecast when goals are planned.
    public bool UseSolar { get; init; }

    // What the home uses by itself in the daytime, in kW. It takes its share of the sun before any goal.
    public decimal HomeUseKw { get; init; }

    // What sold electricity pays per kWh, in the same unit as the price. Own sun costs this much, because it is not sold.
    public decimal SellPrice { get; init; }
}
