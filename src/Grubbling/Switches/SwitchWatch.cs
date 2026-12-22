using Grubbling.Rules;

namespace Grubbling.Switches;

// The devices whose on and off changes are kept. These are the devices the instructions use: the goal devices, the rule
// action targets, and the device of each limit. Only devices that can be switched are kept, so a sensor or a cover is never
// recorded as on or off.
public static class SwitchWatch
{
    public static HashSet<string> DevicesOf(List<Instruction> instructions)
    {
        var devices = new HashSet<string>();
        foreach (var instruction in instructions)
        {
            foreach (var entityId in InstructionValidator.TargetEntityIds(instruction))
            {
                devices.Add(entityId);
            }

            if (RuleLimit.Of(instruction.Rule) is { } limit)
            {
                devices.Add(limit.EntityId);
            }
        }

        devices.RemoveWhere(entityId => !CanBeSwitched(entityId));
        return devices;
    }

    static bool CanBeSwitched(string entityId)
    {
        var dot = entityId.IndexOf('.');
        return dot > 0 && GoalChecks.PlannableDomains.Contains(entityId[..dot]);
    }
}
