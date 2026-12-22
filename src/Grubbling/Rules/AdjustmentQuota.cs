namespace Grubbling.Rules;

// "This may wait, as long as it gets this much in each period." A switch, such as an EV charger's enable switch or a pool
// pump, that the day plan turns on in the hours it picks, until Amount is reached in the period. The look at the coming
// days lets it wait for a cheaper day. Code counts what is done and turns the switch on by itself when the period is
// about to end without it (see QuotaProgress).
public sealed class AdjustmentQuota
{
    // How much the period needs, in Unit.
    public decimal Amount { get; set; }

    // QuotaUnits.Kwh, counted by MeterSensorId, or QuotaUnits.Hours, counted as the time the switch is on.
    public string Unit { get; set; } = QuotaUnits.Kwh;

    // The length of a period in days, 1 to 31. A period of 7 days runs Monday 00:00 to Monday 00:00 in the home's zone.
    public int EveryDays { get; set; } = 7;

    // An energy sensor that counts kWh up, such as a charger's lifetime energy. Required for kWh, left out for hours.
    public string? MeterSensorId { get; set; }

    // How much one hour on gives, in Unit: the power in kW for kWh, such as 7 for a charger. Ignored for hours, which is 1.
    // Code uses it to know when the period is about to end without the amount.
    public decimal PerHour { get; set; } = 1;
}

public static class QuotaUnits
{
    public const string Kwh = "kWh";

    public const string Hours = "hours";

    public static bool IsKnown(string? unit)
    {
        return unit is Kwh or Hours;
    }
}
