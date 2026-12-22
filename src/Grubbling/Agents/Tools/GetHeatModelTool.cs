using System.Globalization;
using System.Text.Json;
using Grubbling.Heat;

namespace Grubbling.Agents;

// The heat models saved last, one per building, so an agent can build on what an earlier run found instead of starting over.
public sealed class GetHeatModelTool(HeatModelStore store) : IAgentTool
{
    public string Name => "get_heat_model";

    public string Description => "Get the heat models saved last, one per building: how each holds its heat, and who wrote it when.";

    public string Level => AgentToolLevels.Read;

    public JsonElement Parameters { get; } = AgentSchema.Parse("""{ "type": "object", "properties": {} }""");

    public async Task<string> RunAsync(JsonElement arguments, AgentToolContext context, CancellationToken ct)
    {
        var models = await store.LoadAsync(ct);
        if (models.Count == 0)
        {
            return AgentAnswer.Json(new { buildings = Array.Empty<object>(), note = "No heat model is saved yet." });
        }

        var buildings = models.Select(model => new
        {
            building = model.Building,
            text = model.Text,
            writtenBy = model.AgentName,
            written = TimeZoneInfo.ConvertTime(model.WrittenUtc, context.Zone).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
        });

        return AgentAnswer.Json(new { buildings });
    }
}
