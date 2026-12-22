using Grubbling.HomeModel;

namespace Grubbling.Rules;

// Checks an adjustment that lets a switch wait for cheap hours, as long as it gets an amount in each period (see
// Adjustment.Quota). Pure code, no I/O.
public static class AdjustmentQuotaChecks
{
    // The energy sensor that counts kWh up. Any other sensor measures something else, so the quota would count the wrong thing.
    const string MeterDomain = "sensor";

    const int MinEveryDays = 1;

    const int MaxEveryDays = 31;

    public static void Check(Adjustment adjustment, AdjustmentQuota quota, HomeDevice? device, Dictionary<string, HomeDevice> devices, Findings findings)
    {
        if (device is not null)
        {
            EntityChecks.CheckNotProtected(device, "change it", findings);
            CheckDomain(device, findings);
        }

        if (adjustment.OnWhenExpensive)
        {
            findings.AddProblem("A quota cannot be combined with onWhenExpensive. Leave one of them out.");
        }

        CheckAmount(quota, findings);
        CheckPeriod(quota, findings);
        CheckUnit(quota, devices, findings);
        CheckReachable(quota, findings);
        CheckLeftOut(adjustment, findings);
    }

    static void CheckDomain(HomeDevice device, Findings findings)
    {
        if (!AdjustmentSwitchChecks.SwitchDomains.Contains(device.Domain))
        {
            findings.AddProblem($"{device.EntityId} cannot be given a quota. It needs a switch or input_boolean.");
        }
    }

    static void CheckAmount(AdjustmentQuota quota, Findings findings)
    {
        if (quota.Amount <= 0)
        {
            findings.AddProblem("The quota amount must be more than 0.");
        }
    }

    static void CheckPeriod(AdjustmentQuota quota, Findings findings)
    {
        if (!IsKnownDays(quota.EveryDays))
        {
            findings.AddProblem($"The quota period, everyDays, must be between {MinEveryDays} and {MaxEveryDays} days.");
        }
    }

    static void CheckUnit(AdjustmentQuota quota, Dictionary<string, HomeDevice> devices, Findings findings)
    {
        if (!QuotaUnits.IsKnown(quota.Unit))
        {
            findings.AddProblem("The quota unit must be kWh or hours.");
            return;
        }

        if (quota.Unit == QuotaUnits.Kwh)
        {
            CheckKwh(quota, devices, findings);
            return;
        }

        CheckHours(quota, findings);
    }

    // kWh is counted by a meter, and the switch gives perHour kW while it is on, so both are needed.
    static void CheckKwh(AdjustmentQuota quota, Dictionary<string, HomeDevice> devices, Findings findings)
    {
        CheckMeter(quota, devices, findings);

        if (quota.PerHour <= 0)
        {
            findings.AddProblem("perHour must be more than 0 for a quota in kWh, such as the charger's power in kW.");
        }
    }

    static void CheckMeter(AdjustmentQuota quota, Dictionary<string, HomeDevice> devices, Findings findings)
    {
        if (string.IsNullOrWhiteSpace(quota.MeterSensorId))
        {
            findings.AddProblem("A quota in kWh needs meterSensorId, the energy sensor that counts kWh up.");
            return;
        }

        var meter = EntityChecks.FindDevice(quota.MeterSensorId, "The quota meter", devices, findings);
        if (meter is not null && meter.Domain != MeterDomain)
        {
            findings.AddProblem($"{meter.EntityId} is not a sensor. A quota in kWh needs an energy sensor.");
        }
    }

    // Hours are counted as the time the switch is on, so no meter is needed.
    static void CheckHours(AdjustmentQuota quota, Findings findings)
    {
        if (!string.IsNullOrWhiteSpace(quota.MeterSensorId))
        {
            findings.AddProblem("A quota in hours has no meter. Leave meterSensorId out.");
        }
    }

    // The switch gives HourlyRate in each hour it is on. The hours that take must fit in the period, or the amount
    // can never be reached. Skipped when a value is already wrong, so the user reads one problem at a time.
    static void CheckReachable(AdjustmentQuota quota, Findings findings)
    {
        var rate = HourlyRate(quota);
        if (quota.Amount <= 0 || rate <= 0 || !IsKnownDays(quota.EveryDays))
        {
            return;
        }

        var hoursNeeded = quota.Amount / rate;
        var hoursInPeriod = quota.EveryDays * 24m;
        if (hoursNeeded > hoursInPeriod)
        {
            findings.AddProblem("The quota needs more hours on than its period has. Lower the amount, raise perHour, or make the period longer.");
        }
    }

    // In kWh the switch gives PerHour each hour. In hours one hour is one hour, so it gives 1.
    static decimal HourlyRate(AdjustmentQuota quota)
    {
        return quota.Unit == QuotaUnits.Kwh ? quota.PerHour : 1;
    }

    // A switch has no setting, so everything that is about a setting, a temperature or a run has no meaning here.
    static void CheckLeftOut(Adjustment adjustment, Findings findings)
    {
        if (adjustment.Runs is not null)
        {
            findings.AddProblem("A quota has no runs. Leave runs out.");
        }

        if (adjustment.Raise is not null)
        {
            findings.AddProblem("A quota has no setting to raise slowly. Leave raise out.");
        }

        if (adjustment.NormalValue is not null)
        {
            findings.AddProblem("A quota has no setting to go back to. Leave normalValue out.");
        }

        if ((adjustment.ReadyBy ?? []).Count > 0 || adjustment.ReadyAtLeast is not null)
        {
            findings.AddProblem("A quota has no ready-by times. Leave readyBy and readyAtLeast out.");
        }

        if ((adjustment.GuardSensorIds ?? []).Count > 0 || adjustment.GuardBelow is not null || adjustment.GuardAbove is not null)
        {
            findings.AddProblem("A quota has no temperature guard. Leave guardSensorIds, guardBelow and guardAbove out.");
        }
    }

    static bool IsKnownDays(int days)
    {
        return days is >= MinEveryDays and <= MaxEveryDays;
    }
}
