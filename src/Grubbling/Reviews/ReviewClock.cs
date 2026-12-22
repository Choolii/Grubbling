namespace Grubbling.Reviews;

// Local days for the reviews. A day is the home's date, the same one the goal checks and the rules use.
public static class ReviewClock
{
    // Yesterday's review is made from this time on. By then every deadline of yesterday has passed its settle time.
    public static readonly TimeOnly ReviewAt = new(1, 0);

    public static DateOnly LocalDay(DateTimeOffset utc, TimeZoneInfo zone)
    {
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utc, zone).DateTime);
    }

    // Takes the local time, so the check is the same in every zone.
    public static bool IsDue(DateTimeOffset localNow)
    {
        return TimeOnly.FromDateTime(localNow.DateTime) >= ReviewAt;
    }
}
