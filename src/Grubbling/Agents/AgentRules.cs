using Grubbling.Rules;

namespace Grubbling.Agents;

// The checks an agent must pass before it is saved. Pure: the caller passes the tool names and model ids that exist.
// The first problem is returned as a plain sentence, or null when the agent is fine.
public static class AgentRules
{
    public const int MaxNameLength = 60;
    public const int MaxMissionLength = 2000;
    public const int MaxScheduleEntries = 6;
    public const int MaxRunsPerDayLimit = 96;
    public const int MaxToolCallsLimit = 30;
    public const int MaxNotifyTargets = 5;

    // The rooms of the entities are needed only to check the devices of the events. Without them, the whole home and the
    // named devices of the scope are the only places an entity can be in.
    static readonly Dictionary<string, string> NoAreas = [];

    // Nothing is protected and no instruction exists, unless the caller says so. The act checks need both to be read from the home.
    static readonly HashSet<string> NoIds = [];

    // The protected devices and the instruction ids are read by the caller, for the act rights and the instructions they may use.
    // The cron clock is read by the caller too: a cron expression is counted in the home's zone, from now.
    public static string? FindProblem(
        Agent agent,
        IReadOnlySet<string> toolNames,
        IReadOnlySet<string> modelIds,
        IReadOnlyDictionary<string, string>? areas = null,
        IReadOnlySet<string>? protectedIds = null,
        IReadOnlySet<string>? instructionIds = null,
        CronClock? cronClock = null,
        IReadOnlyList<Agent>? otherAgents = null)
    {
        var findings = new Findings();

        CheckName(agent.Name, findings);
        CheckMission(agent.Mission, findings);
        CheckModel(agent.ModelId, modelIds, findings);
        CheckSchedule(agent.Schedule, findings);
        CheckCron(agent, cronClock, findings);
        CheckScope(agent.Scope, findings);
        AgentEventRules.Check(agent.Events, agent.Scope, areas ?? NoAreas, findings);
        CheckAgentLinks(agent, otherAgents, findings);
        CheckTools(agent.Tools, toolNames, findings);
        CheckNotifyTargets(agent, findings);
        AgentActionRules.Check(agent, areas ?? NoAreas, protectedIds ?? NoIds, instructionIds ?? NoIds, findings);
        CheckStatus(agent.Status, findings);
        CheckLimits(agent, findings);

        return findings.Problems.FirstOrDefault();
    }

    // An agent that another agent's run starts must name a saved agent other than itself. The links are followed from the
    // named agent, so a link that leads back to this agent would start the two of them in a circle. Without the saved
    // agents, nothing is checked here.
    static void CheckAgentLinks(Agent agent, IReadOnlyList<Agent>? otherAgents, Findings findings)
    {
        if (otherAgents is null)
        {
            return;
        }

        var saved = new Dictionary<string, Agent>();
        foreach (var other in otherAgents)
        {
            saved[other.Id] = other;
        }

        foreach (var ev in agent.Events)
        {
            if (IsAgentLink(ev))
            {
                CheckAgentLink(agent, ev.AgentId!, saved, findings);
            }
        }
    }

    static bool IsAgentLink(AgentEvent ev)
    {
        return ev.Kind == AgentEventKinds.Grubbling && ev.Event == GrubblingEventKinds.AgentDone && ev.AgentId is not null;
    }

    static void CheckAgentLink(Agent agent, string linkedId, Dictionary<string, Agent> saved, Findings findings)
    {
        if (linkedId == agent.Id)
        {
            findings.AddProblem("An agent cannot start itself. Pick another one.");
            return;
        }

        if (!saved.ContainsKey(linkedId))
        {
            findings.AddProblem("The agent that starts this one no longer exists. Pick another one.");
            return;
        }

        if (LinksLeadBack(agent.Id, linkedId, saved))
        {
            findings.AddProblem("These agents would start each other in a circle. Remove one of the links.");
        }
    }

    // Walks the agent_done links from the named agent. Reaching the agent again means the links form a circle.
    static bool LinksLeadBack(string agentId, string startId, Dictionary<string, Agent> saved)
    {
        var seen = new HashSet<string>();
        var queue = new Queue<string>();
        queue.Enqueue(startId);

        while (queue.Count > 0)
        {
            var id = queue.Dequeue();
            if (id == agentId)
            {
                return true;
            }

            if (!seen.Add(id) || !saved.TryGetValue(id, out var node))
            {
                continue;
            }

            foreach (var ev in node.Events)
            {
                if (IsAgentLink(ev))
                {
                    queue.Enqueue(ev.AgentId!);
                }
            }
        }

        return false;
    }

    static void CheckName(string name, Findings findings)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            findings.AddProblem("Give the agent a name.");
        }

        if (name.Length > MaxNameLength)
        {
            findings.AddProblem($"The name is at most {MaxNameLength} characters.");
        }
    }

    static void CheckMission(string mission, Findings findings)
    {
        if (string.IsNullOrWhiteSpace(mission))
        {
            findings.AddProblem("Write what the agent should do.");
        }

        if (mission.Length > MaxMissionLength)
        {
            findings.AddProblem($"The mission is at most {MaxMissionLength} characters.");
        }
    }

    // Null means the drafting model, which is always allowed. A named model must still exist.
    static void CheckModel(string? modelId, IReadOnlySet<string> modelIds, Findings findings)
    {
        if (modelId is not null && !modelIds.Contains(modelId))
        {
            findings.AddProblem("The model is not one of the AI models. Pick one from the list.");
        }
    }

    // The times are checked with the rules' own checks, so a time or a day reads the same in both.
    static void CheckSchedule(List<AgentSchedule> schedule, Findings findings)
    {
        if (schedule.Count > MaxScheduleEntries)
        {
            findings.AddProblem($"A schedule has at most {MaxScheduleEntries} times.");
        }

        foreach (var entry in schedule)
        {
            if (!ScheduleChecks.IsClockTime(entry.At))
            {
                findings.AddProblem($"'{entry.At}' is not a time. Use HH:mm, such as 07:00.");
            }

            ScheduleChecks.CheckDays(entry.Days, findings);
        }
    }

    // The cron expression is checked with the home's zone and the clock. Without the clock the check cannot be made, so the save waits.
    static void CheckCron(Agent agent, CronClock? clock, Findings findings)
    {
        if (string.IsNullOrWhiteSpace(agent.Cron))
        {
            return;
        }

        if (clock is null)
        {
            findings.AddProblem("Grubbling has not read the home's time zone yet. Try again in a minute.");
            return;
        }

        var problem = CronRules.FindProblem(agent.Cron, agent.MaxRunsPerDay, clock.Zone, clock.NowUtc);
        if (problem is not null)
        {
            findings.AddProblem(problem);
        }
    }

    // An agent must see something: the whole home, or at least one room or device.
    static void CheckScope(AgentScope scope, Findings findings)
    {
        if (scope.Areas.Any(area => string.IsNullOrWhiteSpace(area)) || scope.EntityIds.Any(id => string.IsNullOrWhiteSpace(id)))
        {
            findings.AddProblem("A room or a device in the scope has no name.");
        }

        if (!scope.WholeHome && scope.Areas.Count == 0 && scope.EntityIds.Count == 0)
        {
            findings.AddProblem("Pick the whole home, or at least one room or device for the agent to see.");
        }
    }

    static void CheckTools(List<string> tools, IReadOnlySet<string> toolNames, Findings findings)
    {
        foreach (var tool in tools)
        {
            if (!toolNames.Contains(tool))
            {
                findings.AddProblem($"'{tool}' is not a tool. Pick from the list of tools.");
            }

            if (AgentToolbox.MainOnly.Contains(tool))
            {
                findings.AddProblem($"Only Grubbling itself may use '{tool}'. An agent cannot ask other agents.");
            }
        }
    }

    // Only a notify service can be a target, so the notify tool can never call another service. An agent that may notify
    // must name at least one target, or the tool would have nobody to send to.
    static void CheckNotifyTargets(Agent agent, Findings findings)
    {
        foreach (var target in agent.NotifyTargets)
        {
            if (!NotifyTargets.IsTarget(target))
            {
                findings.AddProblem($"'{target}' is not a notify service. Pick one from the list.");
            }
        }

        if (agent.NotifyTargets.Count > MaxNotifyTargets)
        {
            findings.AddProblem($"An agent can notify at most {MaxNotifyTargets} services.");
        }

        if (agent.Tools.Contains(NotifyTool.ToolName) && agent.NotifyTargets.Count == 0)
        {
            findings.AddProblem("Pick who gets the agent's notifications.");
        }
    }

    static void CheckStatus(string status, Findings findings)
    {
        if (status is not (AgentStatus.Active or AgentStatus.Paused))
        {
            findings.AddProblem("The status must be active or paused.");
        }
    }

    static void CheckLimits(Agent agent, Findings findings)
    {
        if (agent.MaxRunsPerDay is < 1 or > MaxRunsPerDayLimit)
        {
            findings.AddProblem($"Runs per day must be between 1 and {MaxRunsPerDayLimit}.");
        }

        if (agent.MaxToolCalls is < 1 or > MaxToolCallsLimit)
        {
            findings.AddProblem($"Tool calls per run must be between 1 and {MaxToolCallsLimit}.");
        }
    }
}
