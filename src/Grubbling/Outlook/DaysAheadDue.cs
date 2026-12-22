namespace Grubbling.Outlook;

// Decides whether the coming days are looked at again on this pass, and why. Once a day, again when a new day of prices
// is published, and an hour after a look the AI did not make. Pure.
public static class DaysAheadDue
{
    public static readonly TimeSpan RetryAfter = TimeSpan.FromHours(1);

    // Null when no look is due.
    public static string? Reason(DaysAhead? last, DateOnly today, DateOnly lastPriceDay, DateTimeOffset nowUtc)
    {
        if (last is null)
        {
            return "First look";
        }

        if (last.Day != today)
        {
            return "New day";
        }

        if (last.LastPriceDay < lastPriceDay)
        {
            return "New prices";
        }

        if (!last.FromAi && nowUtc - last.MadeAtUtc >= RetryAfter)
        {
            return "Trying again";
        }

        return null;
    }
}
