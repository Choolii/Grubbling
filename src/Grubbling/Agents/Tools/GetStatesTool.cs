using System.Text.Json;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;

namespace Grubbling.Agents;

// The current state of up to 20 entities in the scope, with the attributes an agent needs to judge a device.
public sealed class GetStatesTool(DeviceLookup lookup) : IAgentTool
{
    public const int MaxEntities = 20;

    // The attributes that tell what a climate device or a sensor is doing. Others are left out to keep the answer short.
    static readonly string[] MainAttributes = ["temperature", "current_temperature", "hvac_action", "device_class"];

    public string Name => "get_states";

    public string Description => "Get the current state of entities: value, unit, main attributes and when it last changed.";

    public string Level => AgentToolLevels.Read;

    public JsonElement Parameters { get; } = AgentSchema.Parse("""
        {
          "type": "object",
          "properties": {
            "entityIds": { "type": "array", "items": { "type": "string" }, "description": "1 to 20 entity ids" }
          },
          "required": ["entityIds"]
        }
        """);

    public async Task<string> RunAsync(JsonElement arguments, AgentToolContext context, CancellationToken ct)
    {
        var ids = AgentArguments.Strings(arguments, "entityIds");
        if (ids is null || ids.Count is < 1 or > MaxEntities)
        {
            return AgentAnswer.Error($"entityIds must be a list of 1 to {MaxEntities} entity ids.");
        }

        var outside = ids.FirstOrDefault(id => !context.Covers(id));
        if (outside is not null)
        {
            return AgentAnswer.OutOfScope(outside);
        }

        var states = new List<object>();
        foreach (var id in ids)
        {
            states.Add(await ReadAsync(id, context, ct));
        }

        return AgentAnswer.Json(new { states });
    }

    async Task<object> ReadAsync(string entityId, AgentToolContext context, CancellationToken ct)
    {
        var state = await lookup.FindStateAsync(entityId, ct);
        if (state is null)
        {
            return new { entityId, error = "Home Assistant does not know this entity." };
        }

        return new
        {
            entityId = state.EntityId,
            name = HomeOverview.ResolveName(state),
            area = context.AreaOf(state.EntityId),
            state = state.State,
            unit = HomeOverview.ReadText(state, "unit_of_measurement"),
            lastChanged = AgentFormat.Local(state.LastChanged, context.Zone),
            attributes = MainValues(state)
        };
    }

    // Null when the entity has none of the main attributes, so the answer leaves the key out.
    static Dictionary<string, JsonElement>? MainValues(EntityState state)
    {
        var values = new Dictionary<string, JsonElement>();
        foreach (var key in MainAttributes)
        {
            if (state.Attributes.TryGetValue(key, out var value))
            {
                values[key] = value;
            }
        }

        return values.Count == 0 ? null : values;
    }
}
