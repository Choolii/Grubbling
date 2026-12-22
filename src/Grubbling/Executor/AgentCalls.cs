using Grubbling.Agents;

namespace Grubbling.Executor;

// What ServiceRunner needs to know when an agent, not an instruction, asked for a call. It is kept apart so the runner stays
// about the checks. An instruction's call never reaches the agent parts: its AgentId is null.
public sealed class AgentCalls(AgentStore agents)
{
    // The agent may have been paused or deleted after it asked for the call. Only an active agent may act.
    public async Task<string?> FindProblemAsync(string agentId, CancellationToken ct)
    {
        var agent = await agents.GetAsync(agentId, ct);
        return agent?.Status == AgentStatus.Active ? null : "the agent is no longer active.";
    }

    // The name of the agent that asked for the call. Null for an instruction's call, and for an agent that was deleted.
    public async Task<string?> NameOfAsync(ActionRequest request, CancellationToken ct)
    {
        if (request.AgentId is null)
        {
            return null;
        }

        var agent = await agents.GetAsync(request.AgentId, ct);
        return agent?.Name;
    }

    // An agent's reason is written as "<agent>: <reason>", so the log says who asked. An instruction's reason is kept as it is.
    public async Task<string> ReasonTextAsync(ActionRequest request, CancellationToken ct)
    {
        var agentName = await NameOfAsync(request, ct);
        return agentName is null ? request.Reason : $"{agentName}: {request.Reason}";
    }

    // An agent's call has no instruction, so the log keeps no instruction id for it, rather than an empty one.
    public static string? InstructionIdOf(ActionRequest request)
    {
        return string.IsNullOrEmpty(request.InstructionId) ? null : request.InstructionId;
    }
}
