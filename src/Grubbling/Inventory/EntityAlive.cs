using System.Globalization;
using Grubbling.HomeAssistant;

namespace Grubbling.Inventory;

// One line on how alive an entity is: ok, unavailable, or silent. Pure.
public static class EntityAlive
{
    // A sensor that has not changed for this long may be broken, or may just be steady. The line is a hint for the
    // user to look at, not a fault that Grubbling acts on.
    public static readonly TimeSpan SilentAfter = TimeSpan.FromDays(7);

    public static string Describe(EntityState entity, DateTimeOffset nowUtc, TimeZoneInfo zone)
    {
        if (entity.State is "unavailable" or "unknown")
        {
            return $"unavailable since {DayOf(entity.LastChanged, zone)}";
        }

        if (entity.Domain == "sensor" && nowUtc - entity.LastUpdated > SilentAfter)
        {
            return $"silent since {DayOf(entity.LastUpdated, zone)}";
        }

        return "ok";
    }

    // "12 Nov". The month is in English, so the line reads the same whatever the browser's language.
    static string DayOf(DateTimeOffset time, TimeZoneInfo zone)
    {
        return TimeZoneInfo.ConvertTime(time, zone).ToString("d MMM", CultureInfo.InvariantCulture);
    }
}
