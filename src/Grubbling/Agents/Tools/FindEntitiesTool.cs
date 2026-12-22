using System.Text.Json;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;

namespace Grubbling.Agents;

// Searches the entities in the agent's scope by name, room or domain. At most 50 are listed, so one search cannot pull in the whole home.
public sealed class FindEntitiesTool(HomeAssistantClient homeAssistant) : IAgentTool
{
    public const int MaxEntities = 50;

    public string Name => "find_entities";

    public string Description => "Find entities in the scope by name, room or type.";

    public string Level => AgentToolLevels.Read;

    public JsonElement Parameters { get; } = AgentSchema.Parse("""
        {
          "type": "object",
          "properties": {
            "query": { "type": "string", "description": "Part of the entity id or name" },
            "area": { "type": "string", "description": "The room" },
            "domain": { "type": "string", "description": "The type, such as light, switch or sensor" }
          }
        }
        """);

    public async Task<string> RunAsync(JsonElement arguments, AgentToolContext context, CancellationToken ct)
    {
        var query = AgentArguments.Text(arguments, "query");
        var area = AgentArguments.Text(arguments, "area");
        var domain = AgentArguments.Text(arguments, "domain");

        var states = await homeAssistant.GetStatesAsync(ct);
        var matches = states
            .Where(state => context.Covers(state.EntityId))
            .Where(state => Matches(state, query, domain, area, context))
            .OrderBy(state => state.EntityId, StringComparer.Ordinal)
            .ToList();

        return AgentAnswer.Json(new
        {
            count = matches.Count,
            entities = matches.Take(MaxEntities).Select(state => AgentEntities.Line(state, context)).ToList()
        });
    }

    // A filter that is blank is no filter. Text is matched without case, as part of the id or the name.
    static bool Matches(EntityState state, string? query, string? domain, string? area, AgentToolContext context)
    {
        if (!string.IsNullOrWhiteSpace(domain) && !string.Equals(state.Domain, domain.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(area) && !Contains(context.AreaOf(state.EntityId), area))
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(query))
        {
            return true;
        }

        // Each word must be in the id or the name, so "bastustuga temperature" finds sensor.bastustuga_tempartur_temperature.
        var text = $"{state.EntityId} {HomeOverview.ResolveName(state)}";
        var words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return words.All(word => Contains(text, word));
    }

    static bool Contains(string? text, string part)
    {
        return text is not null && text.Contains(part.Trim(), StringComparison.OrdinalIgnoreCase);
    }
}
