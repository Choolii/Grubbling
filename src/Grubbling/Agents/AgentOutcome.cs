namespace Grubbling.Agents;

// How a run ended: its status, the summary the agent wrote, and the problem when it failed. The steps and tokens are in the RunTrail.
public sealed record AgentOutcome(string Status, string Summary, string? Problem)
{
    public static AgentOutcome Failed(string problem)
    {
        return new AgentOutcome(AgentRunStatus.Failed, string.Empty, problem);
    }
}
