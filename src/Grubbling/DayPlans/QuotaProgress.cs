using Grubbling.Rules;

namespace Grubbling.DayPlans;

// Where a quota stands: its period, what is done, what is left, and whether the switch must run now so the period does
// not end without the amount. Pure.
public static class QuotaProgress
{
    // Periods are counted from this Monday, so a period of 7 days runs Monday to Monday.
    static readonly DateTime Anchor = new(2024, 1, 1);

    // Code turns the switch on by itself this long before the time it needs runs out, so a slow start still makes it.
    public static readonly TimeSpan Margin = TimeSpan.FromHours(1);

    // The period that holds now, from local midnight to local midnight.
    public static QuotaPeriod PeriodOf(DateTimeOffset nowUtc, TimeZoneInfo zone, int everyDays)
    {
        var days = Math.Max(1, everyDays);
        var localNow = TimeZoneInfo.ConvertTime(nowUtc, zone).DateTime;
        var sinceAnchor = (int)Math.Floor((localNow.Date - Anchor).TotalDays);
        var startLocal = Anchor.AddDays(sinceAnchor - Mod(sinceAnchor, days));
        var endLocal = startLocal.AddDays(days);
        return new QuotaPeriod(ToUtc(startLocal, zone), ToUtc(endLocal, zone));
    }

    // Done is what the record counted, or 0 when the record is for another period.
    public static QuotaStatus StatusOf(AdjustmentQuota quota, QuotaPeriod period, QuotaRecord? record, DateTimeOffset nowUtc)
    {
        var done = record is not null && record.PeriodStartUtc == period.StartUtc ? record.Done : 0m;
        var left = Math.Max(0m, quota.Amount - done);
        var perHour = quota.Unit == QuotaUnits.Hours || quota.PerHour <= 0 ? 1m : quota.PerHour;
        var hoursNeeded = left / perHour;
        var hoursLeft = (decimal)Math.Max(0, (period.EndUtc - nowUtc).TotalHours);
        var mustRun = left > 0 && hoursNeeded + (decimal)Margin.TotalHours >= hoursLeft;
        return new QuotaStatus(period, done, left, Math.Round(hoursNeeded, 2), Math.Round(hoursLeft, 2), left <= 0, mustRun);
    }

    static int Mod(int value, int days)
    {
        var rest = value % days;
        return rest < 0 ? rest + days : rest;
    }

    static DateTimeOffset ToUtc(DateTime local, TimeZoneInfo zone)
    {
        var unspecified = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(unspecified, zone), TimeSpan.Zero);
    }
}

public sealed record QuotaPeriod(DateTimeOffset StartUtc, DateTimeOffset EndUtc);

// Done and Left are in the quota's unit. HoursNeeded is how long the switch must still be on, HoursLeft how long the period
// still runs. Reached says the amount is done. MustRunNow says the switch must be on now, or the period ends short.
public sealed record QuotaStatus(
    QuotaPeriod Period,
    decimal Done,
    decimal Left,
    decimal HoursNeeded,
    decimal HoursLeft,
    bool Reached,
    bool MustRunNow);
