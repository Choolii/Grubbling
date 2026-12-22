namespace Grubbling.Checks;

// What a goal run saved, in the currency of the price unit. A run is compared to running at an average time in the
// window: the difference between that average and the price paid, times the hours run and the device's draw in kW.
// A run at a cheap time saves a positive amount. Null when any part is unknown, or when the unit is not per kWh, as with RunCost.
public static class RunSaving
{
    public static decimal? Of(
        decimal ranHours,
        decimal? averagePrice,
        decimal? windowAveragePrice,
        decimal? powerKw,
        string? unit)
    {
        if (averagePrice is not { } paid)
        {
            return null;
        }

        if (windowAveragePrice is not { } window)
        {
            return null;
        }

        if (powerKw is not { } draw)
        {
            return null;
        }

        if (!RunCost.IsPerKilowattHour(unit))
        {
            return null;
        }

        return (window - paid) * ranHours * draw;
    }
}
