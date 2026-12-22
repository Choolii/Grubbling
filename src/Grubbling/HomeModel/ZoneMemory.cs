namespace Grubbling.HomeModel;

// Remembers the home's time zone between calls. HomeClock is transient, so this memory lives in one singleton.
// Without it every scope would read the zone again, and a failed read would forget the zone that worked before.
public sealed class ZoneMemory
{
    public TimeZoneInfo? Zone { get; private set; }

    // When the zone was last read from Home Assistant, in UTC.
    public DateTimeOffset ReadUtc { get; private set; }

    public void Remember(TimeZoneInfo zone, DateTimeOffset readUtc)
    {
        Zone = zone;
        ReadUtc = readUtc;
    }
}
