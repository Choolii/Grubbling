using Grubbling.HomeModel;

namespace Grubbling.Rules;

// Checks an adjustment that switches its device on for runs (see AdjustmentRuns). Pure code, no I/O.
public static class AdjustmentRunChecks
{
    // Home Assistant's own hvac modes. Off is left out, because it is the mode between runs.
    static readonly HashSet<string> OnModes = ["heat", "cool", "auto", "heat_cool", "dry", "fan_only"];

    // A plain switch can run in turns too, such as a heater on a plug. It has no modes, so its run is simply "on".
    public static readonly HashSet<string> SwitchDomains = ["switch", "input_boolean"];

    public const string SwitchOnMode = "on";

    public static void Check(Adjustment adjustment, AdjustmentRuns runs, HomeDevice? device, Findings findings)
    {
        if (device is not null && device.Domain != "climate" && !SwitchDomains.Contains(device.Domain))
        {
            findings.AddProblem($"{device.EntityId} cannot run in turns. Runs need a climate device or a switch.");
        }

        CheckOnMode(runs, device, findings);
        CheckMinutes(runs, findings);
        CheckFloor(adjustment, findings);
        CheckLeftOut(adjustment, findings);
    }

    public static bool IsSwitch(string? entityId)
    {
        var domain = entityId?.Split('.')[0];
        return domain is not null && SwitchDomains.Contains(domain);
    }

    static void CheckOnMode(AdjustmentRuns runs, HomeDevice? device, Findings findings)
    {
        if (device is not null && SwitchDomains.Contains(device.Domain))
        {
            if (runs.OnMode != SwitchOnMode)
            {
                findings.AddProblem($"A switch runs in the mode '{SwitchOnMode}'.");
            }

            return;
        }

        if (!OnModes.Contains(runs.OnMode))
        {
            findings.AddProblem($"'{runs.OnMode}' is not a mode to run in. Use one of: {string.Join(", ", OnModes)}.");
        }
    }

    static void CheckMinutes(AdjustmentRuns runs, Findings findings)
    {
        if (runs.MaxMinutes < AdjustmentRuns.MinMinutes || runs.MaxMinutes > AdjustmentRuns.MaxAllowedMinutes)
        {
            findings.AddProblem($"maxMinutes must be between {AdjustmentRuns.MinMinutes} and {AdjustmentRuns.MaxAllowedMinutes}.");
        }

        if (runs.CheapMaxMinutes is not { } cheap)
        {
            return;
        }

        if (cheap < runs.MaxMinutes || cheap > AdjustmentRuns.MaxAllowedMinutes)
        {
            findings.AddProblem($"cheapMaxMinutes must be at least maxMinutes and at most {AdjustmentRuns.MaxAllowedMinutes}.");
        }
    }

    // The floor is why the device runs at all, so it is needed. A run set below the floor could never lift the room over it.
    static void CheckFloor(Adjustment adjustment, Findings findings)
    {
        if (adjustment.GuardBelow is not { } floor || (adjustment.GuardSensorIds ?? []).Count == 0)
        {
            findings.AddProblem("Runs need a temperature to keep, guardBelow, and the sensor that reads it.");
            return;
        }

        if (adjustment.MinValue < floor)
        {
            findings.AddProblem("The lowest setting must be at least guardBelow, so a run lifts the room over it.");
        }
    }

    // Between runs the device is off, so there is no setting to go back to and no ready-by time to keep.
    static void CheckLeftOut(Adjustment adjustment, Findings findings)
    {
        if (adjustment.NormalValue is not null)
        {
            findings.AddProblem("Runs have no setting to go back to. Leave normalValue out.");
        }

        if ((adjustment.ReadyBy ?? []).Count > 0)
        {
            findings.AddProblem("Runs have no ready-by times. Leave readyBy out.");
        }
    }
}
