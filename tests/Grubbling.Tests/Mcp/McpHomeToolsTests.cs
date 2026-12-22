using System.Net;
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Grubbling.Executor;
using Grubbling.HomeModel;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Mcp;

// The Home, prices, reviews, inventory and storage tools call the page's API, so they answer and check as the page does.
// A change needs the client's right, and is written on the timeline under the client's name.
public sealed class McpHomeToolsTests
{
    [Fact]
    public async Task AddHomeNote_ThenGetHomeNotes_ShowsIt()
    {
        await using var rig = new PlannerRig();
        await using var server = await McpTestServer.StartAsync(rig, enabled: true, canChange: true);
        await using var client = await server.ConnectAsync();

        await TextAsync(client, "add_home_note", new() { ["text"] = "The hall light is for guests" });
        var answer = await TextAsync(client, "get_home_notes", new());

        Assert.Contains("The hall light is for guests", answer);
    }

    [Fact]
    public async Task DeleteHomeNote_RemovesTheNote_AndIsWrittenOnTheTimeline()
    {
        await using var rig = new PlannerRig();
        var note = await rig.Get<HomeStore>().AddNoteAsync("Keep the hall dark", null);
        await using var server = await McpTestServer.StartAsync(rig, enabled: true, canChange: true);
        await using var client = await server.ConnectAsync();

        await TextAsync(client, "delete_home_note", new() { ["id"] = note.Id });

        var home = await rig.Get<HomeStore>().LoadAsync();
        Assert.DoesNotContain(home.Notes, item => item.Id == note.Id);
        var entry = Assert.Single(await rig.Get<ActionLog>().ListAsync(50), item => item.Kind == LogKinds.McpChange);
        Assert.Equal("Test assistant", entry.AgentName);
        Assert.Equal($"Deleted home note {note.Id}", entry.Message);
    }

    [Fact]
    public async Task GetStatus_AnswersAsThePageDoes()
    {
        await using var rig = new PlannerRig();
        await using var server = await McpTestServer.StartAsync(rig, enabled: true);
        await using var client = await server.ConnectAsync();

        var answer = await TextAsync(client, "get_status", new());

        Assert.Contains("\"dryRun\"", answer);
        Assert.Contains("\"version\"", answer);
    }

    [Fact]
    public async Task SetDeviceSettings_SavesTheChange_AndKeepsTheFieldsLeftOut()
    {
        await using var rig = new PlannerRig();
        ServeHeaterOnTheHomePage(rig);
        await using var server = await McpTestServer.StartAsync(rig, enabled: true, canChange: true);
        await using var client = await server.ConnectAsync();

        await TextAsync(client, "set_device_settings", new()
        {
            ["entity_id"] = PlannerRig.Heater,
            ["nicknames"] = new[] { "boiler" }
        });
        await TextAsync(client, "set_device_settings", new()
        {
            ["entity_id"] = PlannerRig.Heater,
            ["can_shift"] = true
        });

        var home = await rig.Get<HomeStore>().LoadAsync();
        var profile = Assert.Single(home.Devices, item => item.EntityId == PlannerRig.Heater);
        Assert.True(profile.CanShift);
        Assert.Contains("boiler", profile.Nicknames);
    }

    [Fact]
    public async Task SetDeviceSettings_IsRefused_WhenTheHomePageDoesNotShowTheDevice()
    {
        await using var rig = new PlannerRig();
        await using var server = await McpTestServer.StartAsync(rig, enabled: true, canChange: true);
        await using var client = await server.ConnectAsync();

        var answer = await TextAsync(client, "set_device_settings", new()
        {
            ["entity_id"] = PlannerRig.Heater,
            ["can_shift"] = true
        });

        Assert.Contains("is not on the Home page", answer);
        Assert.Empty((await rig.Get<HomeStore>().LoadAsync()).Devices);
    }

    [Fact]
    public async Task AChange_IsRefused_WithoutTheRight()
    {
        await using var rig = new PlannerRig();
        await using var server = await McpTestServer.StartAsync(rig, enabled: true);
        await using var client = await server.ConnectAsync();

        var answer = await TextAsync(client, "add_home_note", new() { ["text"] = "Not allowed" });

        Assert.Contains("may only read", answer);
        Assert.Empty((await rig.Get<HomeStore>().LoadAsync()).Notes);
    }

    // The planner rig serves only the heater's own state, so the home page would not list it. This adds the state list
    // the home page reads, with the heater in it.
    static void ServeHeaterOnTheHomePage(PlannerRig rig)
    {
        var states = JsonSerializer.Serialize(new[]
        {
            new { entity_id = PlannerRig.Heater, state = "off", attributes = new { friendly_name = "Water heater" } }
        });
        rig.Routes["/api/states"] = new FakeRoute(HttpStatusCode.OK, states);
    }

    static async Task<string> TextAsync(McpClient client, string name, Dictionary<string, object?> arguments)
    {
        var result = await client.CallToolAsync(name, arguments);
        return string.Join("", result.Content.OfType<TextContentBlock>().Select(block => block.Text));
    }
}
