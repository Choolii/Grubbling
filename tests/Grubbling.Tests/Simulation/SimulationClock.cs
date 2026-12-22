using System.Globalization;

namespace Grubbling.Tests.Simulation;

// The home's clock for the simulation. Goal times are local to Europe/Stockholm, the zone the fake Home Assistant
// reports, so the simulation uses that zone too. Its clock changes twice a year, which the simulation must survive.
public static class SimulationClock
{
    public const string ZoneId = "Europe/Stockholm";

    public static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById(ZoneId);

    // The moment a local date and time happens, in UTC.
    public static DateTimeOffset At(DateOnly day, TimeOnly time)
    {
        var utc = TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(time), Zone);
        return new DateTimeOffset(utc, TimeSpan.Zero);
    }

    public static DateTimeOffset Midnight(DateOnly day)
    {
        return At(day, TimeOnly.MinValue);
    }

    public static DateTimeOffset ToLocal(DateTimeOffset utc)
    {
        return TimeZoneInfo.ConvertTime(utc, Zone);
    }

    public static DateOnly DateOf(DateTimeOffset utc)
    {
        return DateOnly.FromDateTime(ToLocal(utc).DateTime);
    }

    // HH:mm in the home's zone, the way the plan shows a time.
    public static string ClockText(DateTimeOffset utc)
    {
        return ToLocal(utc).ToString("HH:mm", CultureInfo.InvariantCulture);
    }

    // "Mon 09 Nov", in English whatever the machine's language is, so the report reads the same everywhere.
    public static string DayText(DateOnly day)
    {
        return day.ToString("ddd dd MMM", CultureInfo.InvariantCulture);
    }
}
