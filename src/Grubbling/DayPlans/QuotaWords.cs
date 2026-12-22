using System.Globalization;
using Grubbling.Rules;

namespace Grubbling.DayPlans;

// The sentences a quota writes into the log, in English. Kept apart from the switcher, so it only does the calls.
public static class QuotaWords
{
    public const string StepOver = "The planned hours are over.";

    public const string Inactive = "The instruction is no longer active, so the switch is turned off.";

    // The reason for a switch that is turned on. A planned step gives its own reason. Without a step the period would
    // end short, so the switch runs now.
    public static string TurnOn(DayPlanStep? step, QuotaStatus status, AdjustmentQuota quota, TimeZoneInfo zone)
    {
        if (step is not null)
        {
            return step.Reason;
        }

        var until = TimeZoneInfo.ConvertTime(status.Period.EndUtc, zone).ToString("ddd HH:mm", CultureInfo.InvariantCulture);
        return $"{Amount(status.Left, quota)} is still needed before {until}, so it runs now.";
    }

    public static string Reached(AdjustmentQuota quota)
    {
        return $"The {Amount(quota.Amount, quota)} for the period are done.";
    }

    // Where the period stands, for the instruction's card, such as "12.4 of 40 kWh done, until Mon 7 Dec 00:00."
    public static string Progress(QuotaStatus status, AdjustmentQuota quota, TimeZoneInfo zone)
    {
        var until = TimeZoneInfo.ConvertTime(status.Period.EndUtc, zone).ToString("ddd d MMM HH:mm", CultureInfo.InvariantCulture);
        var done = $"{DayPlanText.Number(Math.Round(status.Done, 1))} of {Amount(quota.Amount, quota)} done";
        return status.Reached ? $"{done} for the period, which ends {until}." : $"{done}, until {until}.";
    }

    static string Amount(decimal value, AdjustmentQuota quota)
    {
        return $"{DayPlanText.Number(value)} {quota.Unit}";
    }
}
