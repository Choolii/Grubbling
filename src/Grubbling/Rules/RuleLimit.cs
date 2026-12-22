namespace Grubbling.Rules;

// A limit: a rule that turns a device off once it has been on for a set time, such as "at most 2 hours". It is a trigger
// with ForMinutes on the device, and a turn_off action on the same device. Worked out from the rule, so it is never stored.
public sealed record RuleLimit(string EntityId, int Minutes)
{
    // The limit of a rule, or null when the rule is not a limit.
    public static RuleLimit? Of(Rule? rule)
    {
        if (rule is null)
        {
            return null;
        }

        foreach (var trigger in rule.AllTriggers)
        {
            if (trigger?.ForMinutes is not { } minutes || string.IsNullOrWhiteSpace(trigger.EntityId))
            {
                continue;
            }

            if (TurnsOff(rule, trigger.EntityId))
            {
                return new RuleLimit(trigger.EntityId, minutes);
            }
        }

        return null;
    }

    static bool TurnsOff(Rule rule, string entityId)
    {
        return (rule.Actions ?? []).Any(action =>
            action is not null
            && action.EntityId == entityId
            && action.Service?.EndsWith(".turn_off", StringComparison.Ordinal) == true);
    }
}
