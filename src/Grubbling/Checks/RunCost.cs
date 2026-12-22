namespace Grubbling.Checks;

// What a goal run cost, in the currency of the price unit: hours run, times the device's draw in kW, times the average price.
// Null when any part is unknown. A unit that is not per kWh, such as a plain "SEK", gives no cost, because the
// draw cannot be turned into energy for it.
public static class RunCost
{
    const string PerKilowattHour = "/kWh";

    public static decimal? Of(decimal ranHours, decimal? averagePrice, decimal? powerKw, string? unit)
    {
        if (averagePrice is not { } price)
        {
            return null;
        }

        if (powerKw is not { } draw)
        {
            return null;
        }

        if (!IsPerKilowattHour(unit))
        {
            return null;
        }

        return ranHours * draw * price;
    }

    // RunSaving uses the same rule, so a unit that gives no cost gives no saving either.
    public static bool IsPerKilowattHour(string? unit)
    {
        return unit is not null && unit.Contains(PerKilowattHour, StringComparison.OrdinalIgnoreCase);
    }
}
