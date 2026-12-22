using Grubbling.Rules;

namespace Grubbling.HomeModel;

// Checks the energy settings before they are saved. A typo here would quietly move every plan, so odd values are refused.
public static class EnergySettingsRules
{
    const decimal MaxVatPercent = 100;

    // Returns the problem in one sentence, or null when the settings are fine.
    public static string? Problem(EnergySettings settings)
    {
        if (settings.VatPercent is < 0 or > MaxVatPercent)
        {
            return $"VAT must be between 0 and {MaxVatPercent} percent.";
        }

        // A markup can be negative, such as a discount, but a grid fee during the day cannot.
        if (settings.DayFeePerKwh < 0)
        {
            return "The weekday daytime fee cannot be below zero.";
        }

        var from = ScheduleChecks.ParseClock(settings.DayFeeFrom);
        var to = ScheduleChecks.ParseClock(settings.DayFeeTo);
        if (from is null || to is null || from >= to)
        {
            return "The daytime fee needs two times in HH:mm, the first before the second.";
        }

        if (settings.MaxPowerKw is <= 0)
        {
            return "The power limit must be above zero. Leave it empty for no limit.";
        }

        if (settings.HomeUseKw < 0)
        {
            return "The home's own use cannot be below zero.";
        }

        return null;
    }
}
