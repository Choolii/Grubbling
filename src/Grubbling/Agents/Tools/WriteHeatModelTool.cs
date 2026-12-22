using System.Text.Json;
using Grubbling.Heat;

namespace Grubbling.Agents;

// Saves what an agent learned about how one building holds its heat. The newest model of each building is kept, and the
// day plan reads them. It can also take away a building that was named wrongly. A test run saves nothing, the same as the
// other writes.
public sealed class WriteHeatModelTool(HeatModelStore store, TimeProvider timeProvider) : IAgentTool
{
    public string Name => "write_heat_model";

    public string Description => "Save what you learned about how one building holds its heat, or remove a building. The day plan reads them.";

    public string Level => AgentToolLevels.Note;

    public JsonElement Parameters { get; } = AgentSchema.Parse("""
        {
          "type": "object",
          "properties": {
            "building": {
              "type": "string",
              "description": "The building, such as House or Guest cabin. Use the same name every time. At most 40 characters."
            },
            "text": {
              "type": "string",
              "description": "How this building holds its heat, in a few plain sentences with numbers. At most 1200 characters. It replaces the building's model before."
            },
            "remove": {
              "type": "boolean",
              "description": "True to remove the building's model instead, such as one saved under a wrong name. Leave text out then."
            }
          },
          "required": ["building"]
        }
        """);

    public async Task<string> RunAsync(JsonElement arguments, AgentToolContext context, CancellationToken ct)
    {
        var building = AgentArguments.Text(arguments, "building")?.Trim();
        if (string.IsNullOrWhiteSpace(building))
        {
            return AgentAnswer.Error("building is needed: the name of the building, such as House.");
        }

        if (building.Length > HeatModel.MaxBuildingLength)
        {
            return AgentAnswer.Error($"building is at most {HeatModel.MaxBuildingLength} characters.");
        }

        if (IsRemove(arguments))
        {
            return await RemoveAsync(building, context, ct);
        }

        var text = AgentArguments.Text(arguments, "text")?.Trim();
        if (string.IsNullOrWhiteSpace(text))
        {
            return AgentAnswer.Error("text is needed: the heat model to save.");
        }

        if (text.Length > HeatModel.MaxLength)
        {
            return AgentAnswer.Error($"text is at most {HeatModel.MaxLength} characters.");
        }

        if (context.TestRun)
        {
            return AgentAnswer.Json(new { ok = true, testRun = true });
        }

        var model = new HeatModel
        {
            Building = building,
            Text = text,
            AgentName = context.Agent.Name,
            WrittenUtc = timeProvider.GetUtcNow()
        };

        if (!await store.SaveAsync(model, ct))
        {
            return AgentAnswer.Error($"At most {HeatModelStore.MaxBuildings} buildings are kept. Use a name already saved, or remove one.");
        }

        return AgentAnswer.Json(new { ok = true });
    }

    async Task<string> RemoveAsync(string building, AgentToolContext context, CancellationToken ct)
    {
        if (context.TestRun)
        {
            return AgentAnswer.Json(new { ok = true, testRun = true });
        }

        if (!await store.RemoveAsync(building, ct))
        {
            return AgentAnswer.Error($"No heat model is saved for {building}.");
        }

        return AgentAnswer.Json(new { ok = true, removed = building });
    }

    static bool IsRemove(JsonElement arguments)
    {
        return arguments.ValueKind == JsonValueKind.Object
            && arguments.TryGetProperty("remove", out var remove)
            && remove.ValueKind == JsonValueKind.True;
    }
}
