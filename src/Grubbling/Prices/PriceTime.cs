using System.Globalization;
using System.Text.RegularExpressions;

namespace Grubbling.Prices;

// Times in the price lists. A time with an offset, such as 2026-11-06T00:00:00+01:00, is exact. A time without one is a
// local time in the home's zone. Everything here turns times into UTC, so the rest of the code compares them the same way.
public static class PriceTime
{
    // An offset sits at the very end of the text: "Z", "+01:00", "+0100" or "-05:00".
    static readonly Regex OffsetAtEnd = new(@"(Z|[+-]\d{2}:?\d{2})$");

    // Null when the text is not a time, or when it is a local time that does not exist (see LocalToUtc).
    public static DateTimeOffset? Parse(string text, TimeZoneInfo zone)
    {
        if (OffsetAtEnd.IsMatch(text))
        {
            return DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var exact)
                ? exact.ToUniversalTime()
                : null;
        }

        // DateTimeOffset would read a time without an offset as this machine's zone, so a local time is read as one.
        if (!DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var local))
        {
            return null;
        }

        return LocalToUtc(zone, local);
    }

    // Null for a local time that does not exist, such as 02:30 on the night the clocks go forward. On the night the clocks
    // go back, an hour happens twice. The first (summer time) one is used, so the slot starts when that hour first comes.
    public static DateTimeOffset? LocalToUtc(TimeZoneInfo zone, DateTime local)
    {
        if (zone.IsInvalidTime(local))
        {
            return null;
        }

        var offset = zone.IsAmbiguousTime(local)
            ? zone.GetAmbiguousTimeOffsets(local).Max()
            : zone.GetUtcOffset(local);

        return new DateTimeOffset(local, offset).ToUniversalTime();
    }

    // The local date of a UTC moment in the home's zone.
    public static DateOnly DateOf(DateTimeOffset utc, TimeZoneInfo zone)
    {
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utc, zone).DateTime);
    }
}
