using System.Text.Json;

namespace Grubbling.Agents;

// The agents Grubbling may ask, with what each watches. Only the main agent has it (see AgentToolbox.MainOnly).
public sealed class GetAgentsTool(AgentStore agents) : IAgentTool
{
    public const string ToolName = "get_agents";

    // The start of each mission is enough to pick whom to ask.
    const int MissionLength = 300;

    public string Name => ToolName;

    public string Description => "List the other agents: their id, name, status and what they watch.";

    public string Level => AgentToolLevels.Read;

    public JsonElement Parameters { get; } = AgentSchema.Parse("""{ "type": "object", "properties": {} }""");

    public async Task<string> RunAsync(JsonElement arguments, AgentToolContext context, CancellationToken ct)
    {
        var all = await agents.ListAsync(ct);
        return AgentAnswer.Json(all.Select(agent => new
        {
            agent.Id,
            agent.Name,
            agent.Status,
            mission = AgentFormat.Cut(agent.Mission, MissionLength)
        }));
    }
}
