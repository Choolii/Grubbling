using Grubbling.Rules;

namespace Grubbling.DayPlans;

// Counts what a quota got since the last pass. kWh are the meter's rise; a meter that went down was reset, so its new
// reading is the rise. Hours are the time the switch was on, and a gap longer than MaxGap counts as MaxGap, so a pass
// that did not run for a while does not count hours nobody saw. A new period starts again at 0. Pure.
public static class QuotaCounter
{
    public static readonly TimeSpan MaxGap = TimeSpan.FromMinutes(5);

    // meterKwh is the meter's reading now in kWh, or null when it cannot be read. isOn is whether the switch is on now.
    public static QuotaRecord Next(
        string instructionId,
        AdjustmentQuota quota,
        QuotaPeriod period,
        QuotaRecord? record,
        decimal? meterKwh,
        bool isOn,
        DateTimeOffset nowUtc)
    {
        var current = record ?? new QuotaRecord { InstructionId = instructionId, PeriodStartUtc = period.StartUtc };
        if (current.PeriodStartUtc != period.StartUtc)
        {
            current = current with { PeriodStartUtc = period.StartUtc, Done = 0m };
        }

        return quota.Unit == QuotaUnits.Hours
            ? CountHours(current, isOn, nowUtc)
            : CountKwh(current, meterKwh);
    }

    static QuotaRecord CountKwh(QuotaRecord current, decimal? meterKwh)
    {
        if (meterKwh is not { } meter)
        {
            return current;
        }

        if (current.LastMeter is not { } last)
        {
            return current with { LastMeter = meter };
        }

        var rise = meter >= last ? meter - last : meter;
        return current with { Done = current.Done + rise, LastMeter = meter };
    }

    static QuotaRecord CountHours(QuotaRecord current, bool isOn, DateTimeOffset nowUtc)
    {
        if (!isOn)
        {
            return current with { LastSeenOnUtc = null };
        }

        if (current.LastSeenOnUtc is not { } seen)
        {
            return current with { LastSeenOnUtc = nowUtc };
        }

        var gap = nowUtc - seen;
        if (gap > MaxGap)
        {
            gap = MaxGap;
        }

        var hours = (decimal)Math.Max(0, gap.TotalHours);
        return current with { Done = current.Done + hours, LastSeenOnUtc = nowUtc };
    }
}
