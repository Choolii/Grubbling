using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Grubbling.Agents;
using Grubbling.Executor;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Mcp;

// The Agents page's tools call the page's API, so they check and answer as the page does. A change needs the client's right,
// and is written on the timeline under the client's name.
public sealed class McpAgentPageToolsTests
{
    [Fact]
    public async Task CreateAgent_ThenGetAgent_ReadsItBack()
    {
        await using var rig = new PlannerRig();
        await using var server = await McpTestServer.StartAsync(rig, enabled: true, canChange: true);
        await using var client = await server.ConnectAsync();

        var created = await TextAsync(client, "create_agent", new()
        {
            ["name"] = "Water watch",
            ["mission"] = "Keep the water hot for showers.",
            ["schedule"] = """[{"at":"06:30"}]""",
            ["whole_home"] = true
        });
        var id = JsonDocument.Parse(created).RootElement.GetProperty("agent").GetProperty("id").GetString()!;

        var fetched = await TextAsync(client, "get_agent", new() { ["id"] = id });

        var agent = JsonDocument.Parse(fetched).RootElement.GetProperty("agent");
        Assert.Equal("Water watch", agent.GetProperty("name").GetString());
        Assert.Equal("06:30", agent.GetProperty("schedule")[0].GetProperty("at").GetString());
    }

    [Fact]
    public async Task CreateAgent_WithAListThatIsNotJson_IsRefused_AndNothingIsSaved()
    {
        await using var rig = new PlannerRig();
        await using var server = await McpTestServer.StartAsync(rig, enabled: true, canChange: true);
        await using var client = await server.ConnectAsync();

        var answer = await TextAsync(client, "create_agent", new()
        {
            ["name"] = "Water watch",
            ["mission"] = "Keep the water hot for showers.",
            ["schedule"] = "every morning"
        });

        Assert.Contains("schedule is not a JSON list", answer);
        Assert.Empty(await rig.Get<AgentStore>().ListAsync());
    }

    [Fact]
    public async Task PauseAgent_PausesIt_AndWritesTheTimeline()
    {
        await using var rig = new PlannerRig();
        await SaveAgentAsync(rig, "heat1234");
        await using var server = await McpTestServer.StartAsync(rig, enabled: true, canChange: true);
        await using var client = await server.ConnectAsync();

        await TextAsync(client, "pause_agent", new() { ["id"] = "heat1234" });

        var agent = await rig.Get<AgentStore>().GetAsync("heat1234");
        Assert.Equal(AgentStatus.Paused, agent!.Status);
        var entry = Assert.Single(await rig.Get<ActionLog>().ListAsync(50), item => item.Kind == LogKinds.McpChange);
        Assert.Equal("Test assistant", entry.AgentName);
        Assert.Equal("Paused agent heat1234", entry.Message);
    }

    [Fact]
    public async Task DeleteAgent_RemovesIt_AndWritesTheTimeline()
    {
        await using var rig = new PlannerRig();
        await SaveAgentAsync(rig, "heat1234");
        await using var server = await McpTestServer.StartAsync(rig, enabled: true, canChange: true);
        await using var client = await server.ConnectAsync();

        await TextAsync(client, "delete_agent", new() { ["id"] = "heat1234" });

        Assert.Null(await rig.Get<AgentStore>().GetAsync("heat1234"));
        var entry = Assert.Single(await rig.Get<ActionLog>().ListAsync(50), item => item.Kind == LogKinds.McpChange);
        Assert.Equal("Deleted agent heat1234", entry.Message);
    }

    [Fact]
    public async Task AddReadyMadeAgent_MakesTheAgent_AndWritesTheTimeline()
    {
        await using var rig = new PlannerRig();
        await using var server = await McpTestServer.StartAsync(rig, enabled: true, canChange: true);
        await using var client = await server.ConnectAsync();

        await TextAsync(client, "add_ready_made_agent", new() { ["key"] = ReadyMadeAgents.HomeLayoutKey });

        var made = Assert.Single(await rig.Get<AgentStore>().ListAsync());
        Assert.Equal("Home layout", made.Name);
        var entry = Assert.Single(await rig.Get<ActionLog>().ListAsync(50), item => item.Kind == LogKinds.McpChange);
        Assert.Equal($"Added ready-made agent {ReadyMadeAgents.HomeLayoutKey}", entry.Message);
    }

    [Fact]
    public async Task UpdateAgent_ChangesOnlyTheFieldsGiven()
    {
        await using var rig = new PlannerRig();
        await SaveAgentAsync(rig, "heat1234");
        await using var server = await McpTestServer.StartAsync(rig, enabled: true, canChange: true);
        await using var client = await server.ConnectAsync();

        var answer = await TextAsync(client, "update_agent", new() { ["id"] = "heat1234", ["name"] = "Hot water" });

        Assert.DoesNotContain("mcpError", answer);
        var agent = await rig.Get<AgentStore>().GetAsync("heat1234");
        Assert.Equal("Hot water", agent!.Name);
        Assert.Equal("Keep the water hot for showers.", agent.Mission);
        Assert.Equal("06:30", Assert.Single(agent.Schedule).At);
        Assert.Equal(5, agent.MaxRunsPerDay);
    }

    [Fact]
    public async Task AChange_IsRefused_WithoutTheRight()
    {
        await using var rig = new PlannerRig();
        await SaveAgentAsync(rig, "heat1234");
        await using var server = await McpTestServer.StartAsync(rig, enabled: true);
        await using var client = await server.ConnectAsync();

        var answer = await TextAsync(client, "pause_agent", new() { ["id"] = "heat1234" });

        Assert.Contains("may only read", answer);
        Assert.Equal(AgentStatus.Active, (await rig.Get<AgentStore>().GetAsync("heat1234"))!.Status);
    }

    static Task SaveAgentAsync(PlannerRig rig, string id)
    {
        return rig.Get<AgentStore>().SaveAsync(new Agent
        {
            Id = id,
            Name = "Water watch",
            Mission = "Keep the water hot for showers.",
            Schedule = [new AgentSchedule { At = "06:30" }],
            Scope = new AgentScope { WholeHome = true },
            MaxRunsPerDay = 5
        });
    }

    static async Task<string> TextAsync(McpClient client, string name, Dictionary<string, object?> arguments)
    {
        var result = await client.CallToolAsync(name, arguments);
        return string.Join("", result.Content.OfType<TextContentBlock>().Select(block => block.Text));
    }
}
