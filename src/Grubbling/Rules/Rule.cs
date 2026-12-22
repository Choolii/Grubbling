using System.Text.Json.Serialization;

namespace Grubbling.Rules;

// A fixed "when X, do Y". Any of its triggers starts it, the conditions must all hold, then the actions run.
// No AI runs at that point. The lists are nullable because the drafted JSON may leave them out.
public sealed class Rule
{
    // The single trigger. Older files and simple drafts use it. Triggers is the list form, see AllTriggers.
    public RuleTrigger? Trigger { get; set; }

    // Several triggers, for a rule that starts in more than one way, such as a time and a state change.
    public List<RuleTrigger>? Triggers { get; set; }

    public List<RuleCondition>? Conditions { get; set; }

    public List<RuleAction>? Actions { get; set; }

    // Every trigger as one list. Triggers is used when it has entries, otherwise the single Trigger is a list of one.
    // Worked out each time, so it is never stored.
    [JsonIgnore]
    public List<RuleTrigger> AllTriggers
    {
        get
        {
            if (Triggers is { Count: > 0 })
            {
                return Triggers;
            }

            return Trigger is null ? [] : [Trigger];
        }
    }
}
