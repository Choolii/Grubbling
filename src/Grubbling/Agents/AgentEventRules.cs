using Grubbling.Rules;

namespace Grubbling.Agents;

// The checks of an agent's events. Pure: the caller passes the rooms of the entities, so the scope can be checked.
// Each problem is a plain sentence, the same as the checks in AgentRules.
public static class AgentEventRules
{
    public const int MaxEvents = 6;

    public const int MaxForMinutes = 240;

    public static void Check(List<AgentEvent> events, AgentScope scope, IReadOnlyDictionary<string, string> areas, Findings findings)
    {
        if (events.Count > MaxEvents)
        {
            findings.AddProblem($"An agent has at most {MaxEvents} events.");
        }

        foreach (var ev in events)
        {
            CheckEvent(ev, scope, areas, findings);
        }
    }

    static void CheckEvent(AgentEvent ev, AgentScope scope, IReadOnlyDictionary<string, string> areas, Findings findings)
    {
        switch (ev.Kind)
        {
            case AgentEventKinds.State:
                CheckState(ev, scope, areas, findings);
                break;

            case AgentEventKinds.Automation:
                CheckAutomation(ev, findings);
                break;

            case AgentEventKinds.Grubbling:
                CheckGrubbling(ev, findings);
                break;

            default:
                findings.AddProblem($"'{ev.Kind}' is not a kind of event. Pick a device, an automation or a Grubbling event.");
                break;
        }
    }

    static void CheckState(AgentEvent ev, AgentScope scope, IReadOnlyDictionary<string, string> areas, Findings findings)
    {
        if (string.IsNullOrWhiteSpace(ev.EntityId))
        {
            findings.AddProblem("Pick the device that the event is about.");
            return;
        }

        if (ev.Event is not null)
        {
            findings.AddProblem("A device event has no Grubbling kind. Leave it empty.");
        }

        CheckNoAgent(ev, findings);

        if (ev.To is not null && (ev.Above is not null || ev.Below is not null))
        {
            findings.AddProblem("A device event either becomes a state or goes above or below a number, not both.");
        }

        // "Between" is written as goes above and goes below together, so the lower limit must come first.
        if (ev.Above is { } above && ev.Below is { } below && above >= below)
        {
            findings.AddProblem("'Goes above' must be lower than 'goes below', so the value lies between them.");
        }

        CheckForMinutes(ev, findings);

        var area = areas.GetValueOrDefault(ev.EntityId);
        if (!scope.Covers(ev.EntityId, area))
        {
            findings.AddProblem($"Add {ev.EntityId} to what the agent may see.");
        }
    }

    static void CheckForMinutes(AgentEvent ev, Findings findings)
    {
        if (ev.ForMinutes is null)
        {
            return;
        }

        if (ev.ForMinutes is < 1 or > MaxForMinutes)
        {
            findings.AddProblem($"The wait is between 1 and {MaxForMinutes} minutes.");
        }

        // A wait counts how long a state holds, so a change of any kind is not enough.
        if (!AgentEventMatch.HasCondition(ev))
        {
            findings.AddProblem("A wait needs a state that holds: becomes, goes above or goes below.");
        }
    }

    static void CheckAutomation(AgentEvent ev, Findings findings)
    {
        if (string.IsNullOrWhiteSpace(ev.EntityId) || !ev.EntityId.StartsWith("automation.", StringComparison.Ordinal))
        {
            findings.AddProblem("Name the automation by its entity id, such as automation.ac_bastu.");
        }

        if (ev.To is not null || ev.Above is not null || ev.Below is not null || ev.ForMinutes is not null || ev.Event is not null)
        {
            findings.AddProblem("An automation event has only the automation's entity id.");
        }

        CheckNoAgent(ev, findings);
    }

    static void CheckGrubbling(AgentEvent ev, Findings findings)
    {
        if (!GrubblingEventKinds.IsKnown(ev.Event))
        {
            findings.AddProblem($"'{ev.Event}' is not a Grubbling event. Pick one from the list.");
        }

        if (ev.EntityId is not null || ev.To is not null || ev.Above is not null || ev.Below is not null || ev.ForMinutes is not null)
        {
            findings.AddProblem("A Grubbling event has no device or numbers. Leave those empty.");
        }

        // Only the other-agent event names an agent. Its agent is checked against the saved agents in AgentRules.
        if (ev.Event == GrubblingEventKinds.AgentDone)
        {
            if (string.IsNullOrWhiteSpace(ev.AgentId))
            {
                findings.AddProblem("Pick the agent whose finished run starts this one.");
            }

            return;
        }

        CheckNoAgent(ev, findings);
    }

    // Only "another agent finished a run" names an agent. Every other kind of event must leave it empty.
    static void CheckNoAgent(AgentEvent ev, Findings findings)
    {
        if (ev.AgentId is not null)
        {
            findings.AddProblem("Only 'Another agent finished a run' names an agent. Leave it empty.");
        }
    }
}
