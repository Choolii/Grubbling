using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Grubbling.Agents;
using Grubbling.HomeModel;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Mcp;

public sealed class McpAgentToolsTests
{
    [Fact]
    public async Task ListAgents_ShowsScheduleLatestRun_CutsLongMissions_AndFiltersByStatus()
    {
        await using var rig = new PlannerRig();
        await using var server = await McpTestServer.StartAsync(rig, enabled: true);
        await using var client = await server.ConnectAsync();

        var agents = rig.Get<AgentStore>();
        await agents.SaveAsync(new Agent
        {
            Id = "heat1234",
            Name = "Water watch",
            Mission = "Keep the water hot for showers.",
            Schedule = [new AgentSchedule { At = "06:30" }, new AgentSchedule { At = "18:00", Days = ["mon", "tue"] }],
            Events = [new AgentEvent { Kind = AgentEventKinds.Grubbling, Event = GrubblingEventKinds.NewPrices }],
            Tools = ["get_prices"]
        });
        await agents.SaveAsync(new Agent
        {
            Id = "quiet22",
            Name = "Quiet",
            Mission = new string('x', 400),
            Status = AgentStatus.Paused
        });

        var runs = rig.Get<AgentRunStore>();
        await runs.SaveAsync(Run("heat1234", rig.Time.Now.AddDays(-40), testRun: false));
        await runs.SaveAsync(Run("heat1234", rig.Time.Now.AddDays(-2), testRun: false));
        await runs.SaveAsync(Run("heat1234", rig.Time.Now.AddHours(-1), testRun: true));

        var all = await Call(client, "list_agents");
        Assert.Equal("ok", all.GetProperty("status").GetString());
        Assert.Equal(2, all.GetProperty("agents").GetArrayLength());

        var water = all.GetProperty("agents").EnumerateArray().Single(item => item.GetProperty("id").GetString() == "heat1234");
        Assert.Equal("06:30 every day; 18:00 mon, tue", water.GetProperty("schedule").GetString());
        Assert.Equal("grubbling", water.GetProperty("eventKinds").EnumerateArray().Single().GetString());
        Assert.Equal("get_prices", water.GetProperty("tools").EnumerateArray().Single().GetString());
        Assert.Equal(2, water.GetProperty("runsLast30Days").GetInt32());
        var latestRun = water.GetProperty("latestRun");
        Assert.True(latestRun.GetProperty("testRun").GetBoolean());
        Assert.Equal(rig.Time.Now.AddHours(-1), latestRun.GetProperty("startedUtc").GetDateTimeOffset());

        var quiet = all.GetProperty("agents").EnumerateArray().Single(item => item.GetProperty("id").GetString() == "quiet22");
        Assert.Equal("none", quiet.GetProperty("schedule").GetString());
        Assert.Equal(JsonValueKind.Null, quiet.GetProperty("latestRun").ValueKind);
        var mission = quiet.GetProperty("mission").GetString()!;
        Assert.Equal(301, mission.Length);
        Assert.EndsWith("…", mission);

        var paused = await Call(client, "list_agents", new() { ["status"] = "paused" });
        var onlyPaused = Assert.Single(paused.GetProperty("agents").EnumerateArray());
        Assert.Equal("quiet22", onlyPaused.GetProperty("id").GetString());

        var invalid = await Call(client, "list_agents", new() { ["status"] = "deleted" });
        Assert.Equal("invalid_input", invalid.GetProperty("status").GetString());
    }

    [Fact]
    public async Task GetMemory_ReturnsNotesNewestFirst_AndOnlyWaitingSuggestions()
    {
        await using var rig = new PlannerRig();
        await using var server = await McpTestServer.StartAsync(rig, enabled: true);
        await using var client = await server.ConnectAsync();

        var home = rig.Get<HomeStore>();
        await home.AddNoteAsync("The floor takes 2 hours to warm up.", null);
        await Task.Delay(30);
        await home.AddNoteAsync("The bathroom light is on a timer.", "light.bath");

        var suggestions = rig.Get<AgentSuggestionStore>();
        await suggestions.AddAsync(Suggestion("The sauna floor takes 2 hours to warm up.", "Sauna watch"));
        var answered = Suggestion("An old idea.", "Sauna watch");
        await suggestions.AddAsync(answered);
        await suggestions.TryAnswerAsync(answered.Id, AgentSuggestionStatus.Dismissed);

        var memory = await Call(client, "get_memory");
        Assert.Equal("ok", memory.GetProperty("status").GetString());

        var notes = memory.GetProperty("notes").EnumerateArray().ToArray();
        Assert.Equal(2, notes.Length);
        Assert.Equal("The bathroom light is on a timer.", notes[0].GetProperty("text").GetString());
        Assert.Equal("light.bath", notes[0].GetProperty("entityId").GetString());
        Assert.Equal("The floor takes 2 hours to warm up.", notes[1].GetProperty("text").GetString());

        var pending = Assert.Single(memory.GetProperty("pendingSuggestions").EnumerateArray());
        Assert.Equal("The sauna floor takes 2 hours to warm up.", pending.GetProperty("text").GetString());
        Assert.Equal("Sauna watch", pending.GetProperty("agentName").GetString());
        Assert.Equal(AgentSuggestionKinds.Memory, pending.GetProperty("kind").GetString());
    }

    static AgentRun Run(string agentId, DateTimeOffset started, bool testRun)
    {
        return new AgentRun
        {
            AgentId = agentId,
            AgentName = "Water watch",
            Trigger = testRun ? "Test run" : "Scheduled 06:30",
            TestRun = testRun,
            StartedUtc = started,
            FinishedUtc = started.AddMinutes(1),
            Status = AgentRunStatus.Done,
            Summary = "Checked the water."
        };
    }

    static AgentSuggestion Suggestion(string text, string agentName)
    {
        return new AgentSuggestion
        {
            AgentId = "sauna01",
            AgentName = agentName,
            RunId = "run0001",
            Kind = AgentSuggestionKinds.Memory,
            Text = text,
            Reason = "The sauna was cold until 09:00.",
            CreatedUtc = DateTimeOffset.UtcNow
        };
    }

    static async Task<JsonElement> Call(
        McpClient client,
        string name,
        Dictionary<string, object?>? arguments = null)
    {
        var result = await client.CallToolAsync(name, arguments ?? new());
        Assert.True(
            result.StructuredContent.HasValue,
            $"{name} failed: {string.Join(" | ", result.Content.OfType<TextContentBlock>().Select(item => item.Text))}");
        return result.StructuredContent!.Value;
    }
}
