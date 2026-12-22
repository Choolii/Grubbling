using Grubbling.HomeModel;

namespace Grubbling.Rules;

// Checks the parts of a rule that decide when it runs: the triggers and the conditions.
// The actions are checked in ActionChecks.
public static class RuleChecks
{
    public const int MinForMinutes = 1;
    public const int MaxForMinutes = 1440;
    public const int MaxOffsetMinutes = 180;

    public static void Check(Rule rule, Dictionary<string, HomeDevice> devices, Findings findings)
    {
        if (rule.AllTriggers.Count == 0)
        {
            findings.AddProblem("The rule has no trigger.");
        }
        else
        {
            CheckTriggers(rule, devices, findings);
        }

        foreach (var condition in rule.Conditions ?? [])
        {
            // The drafted JSON can hold null entries. They are reported, never dereferenced.
            if (condition is null)
            {
                findings.AddProblem("An empty condition entry was found.");
                continue;
            }

            CheckCondition(condition, devices, findings);
        }

        if (rule.Actions is null or { Count: 0 })
        {
            findings.AddProblem("The rule has no actions.");
        }
        else
        {
            ActionChecks.CheckAll(rule.Actions, devices, findings);
        }

        WarnAboutOpenStateTriggers(rule, findings);
    }

    static void CheckTriggers(Rule rule, Dictionary<string, HomeDevice> devices, Findings findings)
    {
        // AllTriggers reads only Triggers when it has entries, so a single trigger beside it would be dropped without a word.
        if (rule.Trigger is not null && rule.Triggers is { Count: > 0 })
        {
            findings.AddProblem("The rule has both a trigger and a list of triggers. Use one of them.");
        }

        foreach (var trigger in rule.AllTriggers)
        {
            // The drafted JSON can hold null entries. They are reported, never dereferenced.
            if (trigger is null)
            {
                findings.AddProblem("An empty trigger entry was found.");
                continue;
            }

            CheckTrigger(trigger, devices, findings);
            CheckForMinutes(trigger, findings);
            CheckOffset(trigger, findings);
        }

        CheckDaysOnlyForTime(rule, findings);
    }

    static void CheckTrigger(RuleTrigger trigger, Dictionary<string, HomeDevice> devices, Findings findings)
    {
        switch (trigger.Type)
        {
            case RuleTypes.Time:
                CheckTimeTrigger(trigger, findings);
                break;

            case RuleTypes.Sunrise:
            case RuleTypes.Sunset:
                ScheduleChecks.CheckDays(trigger.Days, findings);
                break;

            case RuleTypes.State:
                EntityChecks.FindDevice(trigger.EntityId, "The state trigger", devices, findings);
                break;

            case RuleTypes.Numeric:
                EntityChecks.FindDevice(trigger.EntityId, "The numeric trigger", devices, findings);
                CheckLimit(trigger.Above, trigger.Below, "The numeric trigger", findings);
                break;

            default:
                findings.AddProblem($"'{trigger.Type}' is not a trigger type. Use time, sunrise, sunset, state or numeric.");
                break;
        }
    }

    static void CheckTimeTrigger(RuleTrigger trigger, Findings findings)
    {
        if (!ScheduleChecks.IsClockTime(trigger.At))
        {
            findings.AddProblem("The time trigger needs a time in HH:mm, such as 06:30.");
        }

        ScheduleChecks.CheckDays(trigger.Days, findings);
    }

    // A "for" time is how long the new state must last. Only a state or numeric trigger can wait like that. A state
    // trigger also needs a "to" state, because "any change for 2 hours" would mean nothing.
    static void CheckForMinutes(RuleTrigger trigger, Findings findings)
    {
        if (trigger.ForMinutes is null)
        {
            return;
        }

        if (trigger.Type is not (RuleTypes.State or RuleTypes.Numeric))
        {
            findings.AddProblem("forMinutes only works with a state or numeric trigger.");
            return;
        }

        if (trigger.ForMinutes is < MinForMinutes or > MaxForMinutes)
        {
            findings.AddProblem($"The trigger needs forMinutes between {MinForMinutes} and {MaxForMinutes}.");
        }

        if (trigger.Type == RuleTypes.State && string.IsNullOrWhiteSpace(trigger.To))
        {
            findings.AddProblem("The state trigger needs a 'to' state when forMinutes is set, such as on.");
        }
    }

    // An offset on another trigger would be dropped without a word, so it is refused.
    static void CheckOffset(RuleTrigger trigger, Findings findings)
    {
        if (trigger.OffsetMinutes is not { } offset)
        {
            return;
        }

        if (trigger.Type is not (RuleTypes.Sunrise or RuleTypes.Sunset))
        {
            findings.AddProblem("offsetMinutes only works with a sunrise or sunset trigger.");
            return;
        }

        if (offset is < -MaxOffsetMinutes or > MaxOffsetMinutes)
        {
            findings.AddProblem($"The trigger needs offsetMinutes between -{MaxOffsetMinutes} and {MaxOffsetMinutes}.");
        }
    }

    static void CheckCondition(RuleCondition condition, Dictionary<string, HomeDevice> devices, Findings findings)
    {
        switch (condition.Type)
        {
            case RuleTypes.State:
                CheckStateCondition(condition, devices, findings);
                break;

            case RuleTypes.Numeric:
                EntityChecks.FindDevice(condition.EntityId, "The numeric condition", devices, findings);
                CheckLimit(condition.Above, condition.Below, "The numeric condition", findings);
                break;

            case RuleTypes.TimeBetween:
                CheckTimeBetween(condition, findings);
                break;

            case RuleTypes.Any:
                CheckAny(condition, devices, findings);
                break;

            default:
                findings.AddProblem($"'{condition.Type}' is not a condition type. Use state, numeric, time_between or any.");
                break;
        }
    }

    // One level only. A rule with "or" inside "or" is hard to read, and the drafting prompt never writes one.
    static void CheckAny(RuleCondition condition, Dictionary<string, HomeDevice> devices, Findings findings)
    {
        if (condition.AnyOf is not { Count: >= 2 } alternatives)
        {
            findings.AddProblem("The any condition needs at least two conditions in anyOf.");
            return;
        }

        foreach (var alternative in alternatives)
        {
            if (alternative is null || alternative.Type == RuleTypes.Any)
            {
                findings.AddProblem("The any condition can only hold state, numeric and time_between conditions.");
                continue;
            }

            CheckCondition(alternative, devices, findings);
        }
    }

    static void CheckStateCondition(RuleCondition condition, Dictionary<string, HomeDevice> devices, Findings findings)
    {
        EntityChecks.FindDevice(condition.EntityId, "The state condition", devices, findings);

        if (string.IsNullOrWhiteSpace(condition.Is))
        {
            findings.AddProblem("The state condition needs an 'is' state, such as on.");
        }
    }

    static void CheckTimeBetween(RuleCondition condition, Findings findings)
    {
        var after = ScheduleChecks.ParseClock(condition.After);
        var before = ScheduleChecks.ParseClock(condition.Before);
        if (after is null || before is null)
        {
            findings.AddProblem("The time_between condition needs after and before, both in HH:mm.");
            return;
        }

        // Home Assistant holds all day when the two times are equal, so the window could not mean what it says.
        if (after == before)
        {
            findings.AddProblem("The time_between condition needs two different times for after and before.");
        }
    }

    // A numeric check needs a limit to compare with. Without one it would never fire.
    // With both limits, above must not be higher than below, or no value could satisfy both.
    static void CheckLimit(decimal? above, decimal? below, string owner, Findings findings)
    {
        if (above is null && below is null)
        {
            findings.AddProblem($"{owner} needs above or below.");
            return;
        }

        if (above is not null && below is not null && above > below)
        {
            findings.AddProblem($"{owner} has above higher than below, so it could never hold.");
        }
    }

    // Days are only translated for a single time, sunrise or sunset trigger. The days are a condition of the whole automation, so with another
    // trigger, or with several triggers, they would be dropped or apply to the wrong one. They are refused.
    static void CheckDaysOnlyForTime(Rule rule, Findings findings)
    {
        foreach (var trigger in rule.AllTriggers)
        {
            if (trigger is null || trigger.Days is null)
            {
                continue;
            }

            if (!RuleTypes.IsDaily(trigger.Type))
            {
                findings.AddProblem("Days only work with a time, sunrise or sunset trigger. Remove the days, or use one of those.");
                return;
            }

            if (rule.AllTriggers.Count > 1)
            {
                findings.AddProblem("Days only work when the rule has one time trigger. Remove the days, or use one time trigger.");
                return;
            }
        }
    }

    // A state trigger with no conditions and no "to" fires on every change of the device, which can be often.
    // That is allowed, so it is a warning and not a problem.
    static void WarnAboutOpenStateTriggers(Rule rule, Findings findings)
    {
        if (rule.Conditions is { Count: > 0 })
        {
            return;
        }

        foreach (var trigger in rule.AllTriggers)
        {
            // A blank entity is already reported as a problem, so the warning would only repeat it badly.
            if (trigger is null || trigger.Type != RuleTypes.State || !string.IsNullOrWhiteSpace(trigger.To))
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(trigger.EntityId))
            {
                continue;
            }

            findings.AddWarning($"This rule runs on every change of {trigger.EntityId}, because it has no conditions and no 'to' state. It may run often.");
        }
    }
}
