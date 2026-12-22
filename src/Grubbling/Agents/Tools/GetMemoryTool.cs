using System.Text.Json;
using Grubbling.HomeModel;

namespace Grubbling.Agents;

// The home's notes, the device profiles of the entities in the scope, and the handbooks of things that work together. A
// note about one device is seen only when that device is in the scope. A note about the home as a whole is always seen,
// and a handbook is seen when any of its parts is.
public sealed class GetMemoryTool(HomeStore store) : IAgentTool
{
    public string Name => "get_memory";

    public string Description => "Get the home's notes, the device profiles of the entities in the scope, and the handbooks: things that work together as one, and what to keep in mind about them.";

    public string Level => AgentToolLevels.Read;

    public JsonElement Parameters { get; } = AgentSchema.Parse("""{ "type": "object", "properties": {} }""");

    public async Task<string> RunAsync(JsonElement arguments, AgentToolContext context, CancellationToken ct)
    {
        var home = await store.LoadAsync(ct);
        var devices = home.Devices
            .Where(device => context.Covers(device.EntityId))
            .ToList();

        return AgentAnswer.Json(new
        {
            notes = home.Notes
                .Where(note => note.EntityId is null || context.Covers(note.EntityId))
                .Select(note => new { note.Text, note.EntityId })
                .ToList(),
            devices,
            handbooks = home.Handbooks
                .Where(handbook => handbook.Parts.Any(part => context.Covers(part.EntityId)))
                .Select(handbook => new
                {
                    handbook.Id,
                    handbook.Name,
                    parts = handbook.Parts.Select(part => new { part.EntityId, part.Role }),
                    notes = handbook.Notes.Select(note => note.Text)
                })
                .ToList()
        });
    }
}
