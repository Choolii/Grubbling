using System.Globalization;

namespace Grubbling.DayPlans;

// The numbers the day plan writes into its texts. Invariant culture, so a reason reads the same on every machine.
public static class DayPlanText
{
    // Whole degrees show without a decimal point, and 17.5 shows with one.
    public static string Number(decimal value)
    {
        return value.ToString("0.##", CultureInfo.InvariantCulture);
    }

    public static string Degrees(decimal value)
    {
        return $"{Number(value)} °C";
    }
}
