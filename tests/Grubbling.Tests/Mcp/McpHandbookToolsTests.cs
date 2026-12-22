using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Grubbling.Executor;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Mcp;

// The handbook tools call the page's API, so they check as the page does, and each change is written on the timeline.
public sealed class McpHandbookToolsTests
{
    [Fact]
    public async Task CreateHandbook_ThenAddALine_ListsBoth()
    {
        await using var rig = new PlannerRig();
        rig.Get<StateCache>().Load(
        [
            new EntityState { EntityId = "climate.sauna_ac", State = "off" },
            new EntityState { EntityId = "sensor.sauna_temp", State = "15.5" }
        ]);
        await using var server = await McpTestServer.StartAsync(rig, enabled: true, canChange: true);
        await using var client = await server.ConnectAsync();

        await TextAsync(client, "create_handbook", new()
        {
            ["name"] = "Sauna heat",
            ["parts"] = new[] { "climate.sauna_ac=controls", "sensor.sauna_temp=measures" }
        });
        var handbook = Assert.Single(await rig.Get<HandbookStore>().ListAsync());
        await TextAsync(client, "add_handbook_line", new() { ["id"] = handbook.Id, ["text"] = "Start it with set_hvac_mode." });
        var list = await TextAsync(client, "list_handbooks", new());

        Assert.Contains("Sauna heat", list);
        Assert.Contains("Start it with set_hvac_mode.", list);
        Assert.Equal(HandbookRoles.Measures, handbook.Parts[1].Role);
        Assert.Contains(await rig.Get<ActionLog>().ListAsync(50), item => item.Message == "Made the handbook Sauna heat");
    }

    [Fact]
    public async Task CreateHandbook_WithAnEntityTheHomeLacks_IsRefused()
    {
        await using var rig = new PlannerRig();
        await using var server = await McpTestServer.StartAsync(rig, enabled: true, canChange: true);
        await using var client = await server.ConnectAsync();

        var answer = await TextAsync(client, "create_handbook", new()
        {
            ["name"] = "Sauna heat",
            ["parts"] = new[] { "sensor.nope=measures" }
        });

        Assert.Contains("sensor.nope is not in the home.", answer);
        Assert.Empty(await rig.Get<HandbookStore>().ListAsync());
    }

    static async Task<string> TextAsync(McpClient client, string name, Dictionary<string, object?> arguments)
    {
        var result = await client.CallToolAsync(name, arguments);
        return string.Join("", result.Content.OfType<TextContentBlock>().Select(block => block.Text));
    }
}
