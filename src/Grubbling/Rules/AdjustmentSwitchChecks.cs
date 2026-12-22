using Grubbling.HomeModel;

namespace Grubbling.Rules;

// Checks an adjustment that turns a switch on in the expensive stretches (see Adjustment.OnWhenExpensive). Pure code, no I/O.
public static class AdjustmentSwitchChecks
{
    // Devices that are only on or off. A light or a fan is left out: nothing asks for one to be switched by the price yet.
    public static readonly HashSet<string> SwitchDomains = ["switch", "input_boolean"];

    public static void Check(Adjustment adjustment, HomeDevice? device, Findings findings)
    {
        if (device is not null)
        {
            EntityChecks.CheckNotProtected(device, "change it", findings);
            CheckDomain(device, findings);
        }

        CheckLeftOut(adjustment, findings);
    }

    static void CheckDomain(HomeDevice device, Findings findings)
    {
        if (!SwitchDomains.Contains(device.Domain))
        {
            findings.AddProblem($"{device.EntityId} cannot be switched on when it is expensive. It needs a switch or input_boolean.");
        }
    }

    // A switch has no setting, so everything that is about a setting or a temperature has no meaning here. The lowest and
    // highest setting are not checked: the drafted JSON leaves them out, which reads as 0.
    static void CheckLeftOut(Adjustment adjustment, Findings findings)
    {
        if (adjustment.Runs is not null)
        {
            findings.AddProblem("A switch that is on when it is expensive has no runs. Leave runs out.");
        }

        if (adjustment.Raise is not null)
        {
            findings.AddProblem("A switch has no setting to raise slowly. Leave raise out.");
        }

        if (adjustment.NormalValue is not null)
        {
            findings.AddProblem("A switch has no setting to go back to. Leave normalValue out.");
        }

        if ((adjustment.ReadyBy ?? []).Count > 0 || adjustment.ReadyAtLeast is not null)
        {
            findings.AddProblem("A switch has no ready-by times. Leave readyBy and readyAtLeast out.");
        }

        if ((adjustment.GuardSensorIds ?? []).Count > 0 || adjustment.GuardBelow is not null || adjustment.GuardAbove is not null)
        {
            findings.AddProblem("A switch has no temperature guard. Leave guardSensorIds, guardBelow and guardAbove out.");
        }
    }
}
