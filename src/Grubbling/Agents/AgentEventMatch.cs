using Grubbling.HomeAssistant;

namespace Grubbling.Agents;

// Whether a state change starts a state event. Pure, so the rules can be tested without Home Assistant.
public static class AgentEventMatch
{
    // True when the event has a state to wait for: a text, or a number between its limits.
    public static bool HasCondition(AgentEvent ev)
    {
        return ev.To is not null || ev.Above is not null || ev.Below is not null;
    }

    // True when the state is the one the event waits for. Without a condition nothing holds, because a change is not a state.
    public static bool Holds(AgentEvent ev, EntityState? state)
    {
        if (state is null)
        {
            return false;
        }

        if (ev.To is not null)
        {
            return state.State == ev.To;
        }

        if (ev.Above is null && ev.Below is null)
        {
            return false;
        }

        // A state that is not a number, such as "unavailable", never meets a limit.
        var number = StateValues.NumberOf(state.State);
        return number is not null && InLimits(ev, number.Value);
    }

    // True when the change starts the event: the state holds now and did not hold before. An event with no condition starts
    // on any change of the state text. A change of attributes only does not count.
    public static bool Crosses(AgentEvent ev, StateChange change)
    {
        if (change.NewState is null)
        {
            return false;
        }

        if (!HasCondition(ev))
        {
            return change.OldState?.State != change.NewState.State;
        }

        return Holds(ev, change.NewState) && !Holds(ev, change.OldState);
    }

    // The limits are strict, so a value that is exactly on a limit is not above it or below it.
    static bool InLimits(AgentEvent ev, decimal number)
    {
        if (ev.Above is { } above && number <= above)
        {
            return false;
        }

        if (ev.Below is { } below && number >= below)
        {
            return false;
        }

        return true;
    }
}
