namespace Grubbling.Agents;

// What one tool call knows about its run: the agent, the home's zone, the run's id and whether it is a test run.
// Areas is the room of each entity. It is read once for the run, so the scope is checked without a call per entity.
public sealed class AgentToolContext(Agent agent, TimeZoneInfo zone, string runId, bool testRun, Dictionary<string, string> areas)
{
    public Agent Agent { get; } = agent;

    public TimeZoneInfo Zone { get; } = zone;

    public string RunId { get; } = runId;

    // A test run writes nothing. It shows what the agent would have done, and the run log keeps that.
    public bool TestRun { get; } = testRun;

    // The tools the run has looked up besides its own (see SearchToolsTool). They are sent to the model from the next turn.
    public HashSet<string> LoadedTools { get; } = new(StringComparer.Ordinal);

    // The actions the run has asked for or made through the act tools. Each run may make few (see AgentActLimits).
    public int ActionsThisRun { get; private set; }

    public void CountAction()
    {
        ActionsThisRun++;
    }

    // Whether the agent may see this entity: the whole home, the entity by name, or an entity in one of its rooms.
    public bool Covers(string entityId)
    {
        return Agent.Scope.Covers(entityId, AreaOf(entityId));
    }

    public string? AreaOf(string entityId)
    {
        return areas.TryGetValue(entityId, out var area) ? area : null;
    }
}
