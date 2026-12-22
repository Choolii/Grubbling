namespace Grubbling.Agents;

// The kinds of event that can start an agent. A state event is a device that changes, an automation event is a Home Assistant
// automation that runs, and a grubbling event is something Grubbling itself knows (see GrubblingEventKinds).
public static class AgentEventKinds
{
    public const string State = "state";

    public const string Automation = "automation";

    public const string Grubbling = "grubbling";
}

// The things Grubbling knows that can start an agent. The code that knows each one publishes it under its kind (see AgentEvents).
public static class GrubblingEventKinds
{
    public const string NewPrices = "new_prices";

    public const string LoweringEndedEarly = "lowering_ended_early";

    public const string RuleMissed = "rule_missed";

    public const string GoalMissed = "goal_missed";

    public const string LimitHit = "limit_hit";

    public const string Outage = "outage";

    public const string ReviewDone = "review_done";

    // A device did not do what Grubbling expected after a call, a run or a raise (see StateFollowThrough and EffectCheck).
    public const string ExpectationMissed = "expectation_missed";

    // Another agent finished a run. The agent that finished is named on the event (see AgentEvent.AgentId).
    public const string AgentDone = "agent_done";

    // The words the page shows for each kind. The run's trigger text uses them too, so both read the same.
    static readonly Dictionary<string, string> Words = new()
    {
        [NewPrices] = "New prices came",
        [LoweringEndedEarly] = "A lowering ended early",
        [RuleMissed] = "A rule was missed",
        [GoalMissed] = "A goal was not met in time",
        [LimitHit] = "A limit turned a device off",
        [Outage] = "Many devices became unavailable",
        [ReviewDone] = "The daily review is done",
        [ExpectationMissed] = "A device did not do what was expected",
        [AgentDone] = "Another agent finished a run"
    };

    public static bool IsKnown(string? kind)
    {
        return kind is not null && Words.ContainsKey(kind);
    }

    // Null for a kind that is not known.
    public static string? WordsOf(string kind)
    {
        return Words.GetValueOrDefault(kind);
    }
}
