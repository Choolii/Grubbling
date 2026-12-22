using System.Globalization;

namespace Grubbling.Inventory;

// How one device was used in the last week. Hours is the time it was on. UsualHours is the hours of the day it mostly
// runs, such as "mostly 01–04". MedianKw is the middle power while it was on, when a power sensor measured it.
public sealed record DeviceUse(decimal Hours, string? UsualHours, decimal? MedianKw)
{
    // "On 21 h this week, mostly 01–04, 2.1 kW". A part that is not known is left out.
    public string Line
    {
        get
        {
            var parts = new List<string> { WeekText() };
            if (UsualHours is not null)
            {
                parts.Add(UsualHours);
            }

            if (MedianKw is decimal kw)
            {
                parts.Add($"{kw.ToString("0.##", CultureInfo.InvariantCulture)} kW");
            }

            return string.Join(", ", parts);
        }
    }

    string WeekText()
    {
        if (Hours == 0)
        {
            return "Not on this week";
        }

        return $"On {Math.Round(Hours).ToString("0", CultureInfo.InvariantCulture)} h this week";
    }
}
