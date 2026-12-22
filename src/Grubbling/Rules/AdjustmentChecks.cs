using System.Globalization;
using Grubbling.HomeModel;

namespace Grubbling.Rules;

// Checks an adjustment: the device, the limits the day plan may use, and the sensors that guard comfort.
// Pure code, no I/O.
public static class AdjustmentChecks
{
    // The devices that have a temperature setting an adjustment changes. A number is a setting on its own, such as a
    // heat pump's offset, and Home Assistant shows only the temperature ones to the AI (see HomeOverview).
    public static readonly HashSet<string> AdjustableDomains = ["climate", "water_heater", "number"];

    // Outdoor and indoor sensors both have this class. Only the indoor ones are meant to guard comfort, and the prompt
    // picks those, so this check only makes sure the sensor measures a temperature at all.
    const string TemperatureClass = "temperature";

    public static void Check(Adjustment adjustment, Dictionary<string, HomeDevice> devices, Findings findings)
    {
        var device = EntityChecks.FindDevice(adjustment.EntityId, "The adjustment", devices, findings);

        // A quota is a switch too, so none of the temperature checks below apply to it either.
        if (adjustment.Quota is { } quota)
        {
            AdjustmentQuotaChecks.Check(adjustment, quota, device, devices, findings);
            CheckIntent(adjustment, findings);
            return;
        }

        // A switch has no setting, so none of the temperature checks below apply to it.
        if (adjustment.OnWhenExpensive)
        {
            AdjustmentSwitchChecks.Check(adjustment, device, findings);
            CheckIntent(adjustment, findings);
            return;
        }

        if (device is not null)
        {
            CheckDevice(device, adjustment.Runs is not null, findings);
            CheckInsideDeviceRange(adjustment, device, findings);
        }

        CheckLimits(adjustment, findings);
        CheckReadyBy(adjustment, findings);
        CheckGuards(adjustment, devices, findings);
        CheckIntent(adjustment, findings);

        if (adjustment.Runs is not null)
        {
            AdjustmentRunChecks.Check(adjustment, adjustment.Runs, device, findings);
        }

        if (adjustment.Raise is not null)
        {
            CheckRaise(adjustment.Raise, findings);
        }

        if (adjustment.Effect is not null)
        {
            AdjustmentEffectChecks.Check(adjustment.Effect, devices, findings);
        }
    }

    static void CheckRaise(AdjustmentRaise raise, Findings findings)
    {
        if (raise.Step <= 0)
        {
            findings.AddProblem("raise.step must be more than 0.");
        }

        if (raise.EveryMinutes < AdjustmentRaise.MinMinutes || raise.EveryMinutes > AdjustmentRaise.MaxMinutes)
        {
            findings.AddProblem($"raise.everyMinutes must be between {AdjustmentRaise.MinMinutes} and {AdjustmentRaise.MaxMinutes}.");
        }
    }

    // A switch has no setting, but it can still run in turns, such as a heater on a plug (see AdjustmentRunChecks).
    static void CheckDevice(HomeDevice device, bool runs, Findings findings)
    {
        EntityChecks.CheckNotProtected(device, "change it", findings);

        if (runs && AdjustmentRunChecks.SwitchDomains.Contains(device.Domain))
        {
            return;
        }

        if (!AdjustableDomains.Contains(device.Domain))
        {
            findings.AddProblem($"{device.EntityId} cannot be adjusted. An adjustment needs a climate, water_heater or number.");
        }
    }

    // The device reports its own lowest and highest setting. The limits must stay inside them, because the day plan
    // would otherwise ask the device for a value it refuses.
    static void CheckInsideDeviceRange(Adjustment adjustment, HomeDevice device, Findings findings)
    {
        if (IsOutsideDeviceRange(adjustment.MinValue, device))
        {
            findings.AddProblem($"{Degrees(adjustment.MinValue)} is outside the range {device.EntityId} allows.");
        }

        if (IsOutsideDeviceRange(adjustment.MaxValue, device))
        {
            findings.AddProblem($"{Degrees(adjustment.MaxValue)} is outside the range {device.EntityId} allows.");
        }
    }

    // A device that reports no range is not checked, because there is nothing to compare the limits with.
    static bool IsOutsideDeviceRange(decimal value, HomeDevice device)
    {
        if (device.MinTemperature is { } lowest && value < lowest)
        {
            return true;
        }

        return device.MaxTemperature is { } highest && value > highest;
    }

    static void CheckLimits(Adjustment adjustment, Findings findings)
    {
        if (adjustment.MinValue >= adjustment.MaxValue)
        {
            findings.AddProblem("The lowest setting must be below the highest setting.");
        }

        // The setting to go back to is one the day plan sets, so it must be inside the limits like any other.
        if (adjustment.NormalValue is { } normal && (normal < adjustment.MinValue || normal > adjustment.MaxValue))
        {
            findings.AddProblem("The setting to go back to must be between the lowest and the highest setting.");
        }
    }

    // The times must be written as HH:mm and must not repeat. Each one needs the setting to be ready at, which must be
    // inside the limits, because the day plan could not set a value outside them.
    static void CheckReadyBy(Adjustment adjustment, Findings findings)
    {
        var times = adjustment.ReadyBy ?? [];
        if (times.Count == 0)
        {
            if (adjustment.ReadyAtLeast is not null)
            {
                findings.AddProblem("readyAtLeast is set but there are no ready-by times. Give the times, or leave it out.");
            }

            return;
        }

        if (times.Count > ReadyByRule.MaxTimes)
        {
            findings.AddProblem($"Ready by can hold at most {ReadyByRule.MaxTimes} times.");
        }

        foreach (var time in times)
        {
            if (!ReadyByRule.IsTime(time))
            {
                findings.AddProblem($"{time} is not a time. Write it as HH:mm, such as 06:30.");
            }
        }

        if (times.Distinct().Count() != times.Count)
        {
            findings.AddProblem("A ready-by time can be given only once.");
        }

        if (adjustment.ReadyAtLeast is not { } atLeast)
        {
            findings.AddProblem("The ready-by times need readyAtLeast, the setting the device must have before each one.");
            return;
        }

        if (atLeast < adjustment.MinValue || atLeast > adjustment.MaxValue)
        {
            findings.AddProblem("The setting to be ready at must be between the lowest and the highest setting.");
        }
    }

    // A temperature without sensors guards nothing. Sensors without a temperature are fine: they stop nothing, but the
    // day plan reads them and may watch them, such as the indoor sensors of a heat pump that pre-heats the house.
    static void CheckGuards(Adjustment adjustment, Dictionary<string, HomeDevice> devices, Findings findings)
    {
        // The drafted JSON may write null for the list, which means the same as an empty one: no guard.
        var sensorIds = adjustment.GuardSensorIds ?? [];

        if (sensorIds.Count == 0 && adjustment.GuardBelow is not null)
        {
            findings.AddProblem("The guard needs at least one temperature sensor, because guardBelow is set.");
        }

        if (sensorIds.Count == 0 && adjustment.GuardAbove is not null)
        {
            findings.AddProblem("The upper limit needs at least one temperature sensor, because guardAbove is set.");
        }

        if (adjustment.GuardBelow is { } below && adjustment.GuardAbove is { } above && above <= below)
        {
            findings.AddProblem("guardAbove must be higher than guardBelow, or nothing could ever be raised or lowered.");
        }

        foreach (var sensorId in sensorIds)
        {
            CheckGuardSensor(sensorId, adjustment.EntityId, devices, findings);
        }
    }

    static void CheckGuardSensor(string? sensorId, string? deviceId, Dictionary<string, HomeDevice> devices, Findings findings)
    {
        var sensor = EntityChecks.FindDevice(sensorId, "The guard sensor", devices, findings);
        if (sensor is null || IsOwnTemperature(sensor, deviceId))
        {
            return;
        }

        if (sensor.DeviceClass != TemperatureClass)
        {
            findings.AddProblem($"{sensor.EntityId} is not a temperature sensor.");
        }
    }

    // A water tank guards itself: the adjustment's own device counts as a guard when it reports its temperature.
    static bool IsOwnTemperature(HomeDevice sensor, string? deviceId)
    {
        return sensor.EntityId == deviceId
            && DeviceReadings.KeepsOwnTemperature(sensor.Domain)
            && sensor.CurrentTemperature is not null;
    }

    static void CheckIntent(Adjustment adjustment, Findings findings)
    {
        if (string.IsNullOrWhiteSpace(adjustment.Intent))
        {
            findings.AddProblem("The adjustment needs an intent, the user's purpose in one sentence.");
        }
    }

    // Invariant culture, so the message reads the same on every machine.
    static string Degrees(decimal value)
    {
        return value.ToString("0.##", CultureInfo.InvariantCulture) + " °C";
    }
}
