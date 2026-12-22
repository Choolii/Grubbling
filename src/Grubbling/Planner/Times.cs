namespace Grubbling.Planner;

// Small helpers for comparing UTC times. The planner's pure functions share them, so each rule is written once.
public static class Times
{
    public static DateTimeOffset Later(DateTimeOffset first, DateTimeOffset second)
    {
        return first > second ? first : second;
    }

    public static DateTimeOffset Earlier(DateTimeOffset first, DateTimeOffset second)
    {
        return first < second ? first : second;
    }

    // How long a span overlaps the window from fromUtc to toUtc. Zero when they do not overlap.
    public static TimeSpan Overlap(DateTimeOffset start, DateTimeOffset end, DateTimeOffset fromUtc, DateTimeOffset toUtc)
    {
        var overlapStart = Later(start, fromUtc);
        var overlapEnd = Earlier(end, toUtc);

        if (overlapEnd <= overlapStart)
        {
            return TimeSpan.Zero;
        }

        return overlapEnd - overlapStart;
    }
}
