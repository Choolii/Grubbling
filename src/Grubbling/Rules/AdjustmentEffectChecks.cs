using Grubbling.HomeModel;

namespace Grubbling.Rules;

// Checks the effect a run or a raise should have: a sensor the home has, one kind of limit, and a time to wait. Pure.
public static class AdjustmentEffectChecks
{
    public static void Check(AdjustmentEffect effect, Dictionary<string, HomeDevice> devices, Findings findings)
    {
        EntityChecks.FindDevice(effect.SensorId, "The effect's sensor", devices, findings);

        if ((effect.Above is null) == (effect.Rise is null))
        {
            findings.AddProblem("effect needs either above or rise, not both and not neither.");
        }

        if (effect.Rise is <= 0)
        {
            findings.AddProblem("effect.rise must be more than 0.");
        }

        if (effect.WithinMinutes < AdjustmentEffect.MinMinutes || effect.WithinMinutes > AdjustmentEffect.MaxMinutes)
        {
            findings.AddProblem($"effect.withinMinutes must be between {AdjustmentEffect.MinMinutes} and {AdjustmentEffect.MaxMinutes}.");
        }
    }
}
