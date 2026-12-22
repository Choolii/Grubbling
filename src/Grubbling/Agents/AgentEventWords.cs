using System.Globalization;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;

namespace Grubbling.Agents;

// The trigger text of a run, such as "Event: Electrolux wp71 LED changed from off to heat". The agent reads it as the reason it
// was started, so the words say what happened, in the same words the timeline uses.
public static class AgentEventWords
{
    // A state event that starts at once: a change to the state, or a number that went past a limit.
    public static string StateTrigger(AgentEvent ev, EntityState newState, EntityState? oldState)
    {
        var name = HomeOverview.ResolveName(newState);
        if (ev.To is null && AgentEventMatch.HasCondition(ev))
        {
            return $"Event: {name} went {NumberWords(ev)}, now {newState.State}";
        }

        return $"Event: {name} changed from {oldState?.State ?? "nothing"} to {newState.State}";
    }

    // A state event that waited: "Event: Ytterdörr has been open for 10 minutes".
    public static string WaitTrigger(AgentEvent ev, EntityState state, int minutes)
    {
        var name = HomeOverview.ResolveName(state);
        var condition = ev.To ?? NumberWords(ev);
        return $"Event: {name} has been {condition} for {minutes} minutes";
    }

    public static string AutomationTrigger(string entityId)
    {
        return $"Event: automation {entityId} ran";
    }

    // "Event: Grubbling — A lowering ended early: Luftvärmepumpen: Ended early: ...". The text is left out when there is none.
    public static string GrubblingTrigger(PublishedEvent published)
    {
        var words = GrubblingEventKinds.WordsOf(published.Kind) ?? published.Kind;
        if (string.IsNullOrWhiteSpace(published.Text))
        {
            return $"Event: Grubbling — {words}";
        }

        return $"Event: Grubbling — {words}: {published.Text}";
    }

    // "above 5", "below 3", or "between 3 and 5". Numbers are written with a dot, as Home Assistant writes them.
    static string NumberWords(AgentEvent ev)
    {
        if (ev.Above is { } above && ev.Below is { } below)
        {
            return $"between {Number(above)} and {Number(below)}";
        }

        if (ev.Above is { } onlyAbove)
        {
            return $"above {Number(onlyAbove)}";
        }

        return $"below {Number(ev.Below!.Value)}";
    }

    static string Number(decimal value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }
}
