using Grubbling.Rules;

namespace Grubbling.Agents;

// The checks of an agent's act rights, run when the agent is saved: the devices and services it may act on, its mode, and the
// instructions it may pause or resume. Pure, like AgentRules. The caller passes the rooms and the protected devices, because the
// checks cannot read Home Assistant.
public static class AgentActionRules
{
    public const int MaxActionRights = 10;

    public const int MaxInstructions = 10;

    public static void Check(
        Agent agent,
        IReadOnlyDictionary<string, string> areas,
        IReadOnlySet<string> protectedIds,
        IReadOnlySet<string> instructionIds,
        Findings findings)
    {
        CheckMode(agent, findings);
        CheckRights(agent, areas, protectedIds, findings);
        CheckActTools(agent, findings);
        CheckInstructions(agent, instructionIds, findings);
    }

    // Whether the agent may call this service on this device, by its rights. The service is "domain.service", and its domain
    // must be the device's domain, so a right for a switch does not allow a light service. The table is read again here, so a
    // right that was edited into the file by hand cannot allow a service the table does not.
    public static bool IsListed(Agent agent, string entityId, string service)
    {
        var domain = AgentActionTable.DomainOf(entityId);
        var name = AgentActionTable.ServiceOf(service);
        if (AgentActionTable.DomainOf(service) != domain || !AgentActionTable.Allows(domain, name))
        {
            return false;
        }

        return agent.Actions.Any(right => right.EntityId == entityId && right.Services.Contains(name));
    }

    static void CheckMode(Agent agent, Findings findings)
    {
        if (agent.ActMode is not (AgentActModes.AskFirst or AgentActModes.ActDirectly))
        {
            findings.AddProblem("The way the agent acts must be ask first, or act directly.");
        }
    }

    static void CheckRights(Agent agent, IReadOnlyDictionary<string, string> areas, IReadOnlySet<string> protectedIds, Findings findings)
    {
        if (agent.Actions.Count > MaxActionRights)
        {
            findings.AddProblem($"An agent may act on at most {MaxActionRights} devices.");
        }

        var listed = new HashSet<string>();
        foreach (var right in agent.Actions)
        {
            CheckRight(right, agent, areas, protectedIds, findings);

            if (!listed.Add(right.EntityId))
            {
                findings.AddProblem($"{right.EntityId} is listed twice. Give each device one row.");
            }
        }
    }

    static void CheckRight(
        AgentActionRight right,
        Agent agent,
        IReadOnlyDictionary<string, string> areas,
        IReadOnlySet<string> protectedIds,
        Findings findings)
    {
        if (string.IsNullOrWhiteSpace(right.EntityId))
        {
            findings.AddProblem("A row has no device. Pick one, or remove the row.");
            return;
        }

        // One entity id exactly. Home Assistant also takes a list such as "switch.a,lock.b", which must never get through.
        if (!IsOneEntityId(right.EntityId))
        {
            findings.AddProblem($"'{right.EntityId}' is not a device id, such as switch.heater.");
            return;
        }

        var domain = AgentActionTable.DomainOf(right.EntityId);
        if (!AgentActionTable.Services.ContainsKey(domain))
        {
            findings.AddProblem($"Agents cannot act on {right.EntityId}. Pick a switch, light, fan, input boolean, climate, water heater or cover.");
            return;
        }

        var area = areas.TryGetValue(right.EntityId, out var found) ? found : null;
        if (!agent.Scope.Covers(right.EntityId, area))
        {
            findings.AddProblem($"{right.EntityId} is not in the agent's scope. Pick a device it may see.");
        }

        if (protectedIds.Contains(right.EntityId))
        {
            findings.AddProblem($"{right.EntityId} is protected, so agents cannot act on it.");
        }

        CheckServices(right, domain, findings);
    }

    static void CheckServices(AgentActionRight right, string domain, Findings findings)
    {
        if (right.Services.Count == 0)
        {
            findings.AddProblem($"Pick at least one service for {right.EntityId}.");
        }

        foreach (var service in right.Services)
        {
            if (!AgentActionTable.Allows(domain, service))
            {
                findings.AddProblem($"'{service}' is not a service for {domain}. Pick from the list.");
            }
        }
    }

    // The call tool needs a device to act on, and the pause and resume tools need an instruction to act on.
    static void CheckActTools(Agent agent, Findings findings)
    {
        if (agent.Tools.Contains(CallServiceTool.ToolName) && agent.Actions.Count == 0)
        {
            findings.AddProblem("Pick at least one device and service the agent may use.");
        }

        var pauses = agent.Tools.Contains(PauseInstructionTool.ToolName) || agent.Tools.Contains(ResumeInstructionTool.ToolName);
        if (pauses && agent.Instructions.Count == 0)
        {
            findings.AddProblem("Pick the instructions the agent may pause or resume.");
        }
    }

    static void CheckInstructions(Agent agent, IReadOnlySet<string> instructionIds, Findings findings)
    {
        if (agent.Instructions.Count > MaxInstructions)
        {
            findings.AddProblem($"An agent may pause or resume at most {MaxInstructions} instructions.");
        }

        foreach (var id in agent.Instructions)
        {
            if (!instructionIds.Contains(id))
            {
                findings.AddProblem($"No instruction with id '{id}'. Pick from the list.");
            }
        }
    }

    // Two plain words with one dot between, such as switch.heater. Nothing else is one device.
    static bool IsOneEntityId(string entityId)
    {
        var parts = entityId.Split('.');
        return parts.Length == 2 && parts.All(IsPlainWord);
    }

    static bool IsPlainWord(string word)
    {
        return word.Length > 0 && word.All(letter => letter is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_');
    }
}
