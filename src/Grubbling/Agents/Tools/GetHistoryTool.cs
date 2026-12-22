using System.Text.Json;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;

namespace Grubbling.Agents;

// The history of one entity in the scope over the last hours, as a summary. See AgentHistory for the shape.
public sealed class GetHistoryTool(HomeAssistantClient homeAssistant, DeviceLookup lookup, TimeProvider timeProvider) : IAgentTool
{
    public const int MaxHours = 72;

    public string Name => "get_history";

    public string Description => "Get a summary of an entity's history over the last hours: range and readings for a number, changes for anything else.";

    public string Level => AgentToolLevels.Read;

    public JsonElement Parameters { get; } = AgentSchema.Parse("""
        {
          "type": "object",
          "properties": {
            "entityId": { "type": "string" },
            "hours": { "type": "integer", "minimum": 1, "maximum": 72 }
          },
          "required": ["entityId", "hours"]
        }
        """);

    public async Task<string> RunAsync(JsonElement arguments, AgentToolContext context, CancellationToken ct)
    {
        var entityId = AgentArguments.Text(arguments, "entityId");
        if (string.IsNullOrWhiteSpace(entityId))
        {
            return AgentAnswer.Error("entityId is needed: the entity id to read.");
        }

        var hours = AgentArguments.Int(arguments, "hours");
        if (hours is null || hours is < 1 or > MaxHours)
        {
            return AgentAnswer.Error($"hours must be a number from 1 to {MaxHours}.");
        }

        if (!context.Covers(entityId))
        {
            return AgentAnswer.OutOfScope(entityId);
        }

        var now = timeProvider.GetUtcNow();
        var states = await homeAssistant.GetHistoryAsync(entityId, now - TimeSpan.FromHours(hours.Value), now, ct);
        var state = await lookup.FindStateAsync(entityId, ct);

        return AgentAnswer.Json(new
        {
            entityId,
            name = state is null ? entityId : HomeOverview.ResolveName(state),
            unit = state is null ? null : HomeOverview.ReadText(state, "unit_of_measurement"),
            hours = hours.Value,
            history = AgentHistory.Summarize(states, context.Zone)
        });
    }
}
