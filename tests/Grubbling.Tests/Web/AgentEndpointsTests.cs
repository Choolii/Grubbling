using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Grubbling.Agents;
using Grubbling.Llm;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Web;

// The agents over HTTP. Each test runs the real app with a fake home and a fake model.
public sealed class AgentEndpointsTests
{
    static readonly object SaunaForm = new
    {
        name = "Sauna watch",
        mission = "Watch the sauna heater and say if it behaves strangely.",
        scope = new { wholeHome = true },
        tools = new[] { "get_states" },
        schedule = new[] { new { at = "07:00", days = (string[]?)null } }
    };

    [Fact]
    public async Task Create_SavesTheAgent_WithTheDefaults()
    {
        await using var rig = new AgentRig();
        using var client = rig.App.CreateClient();

        var response = await client.PostAsJsonAsync("/api/agents", SaunaForm);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        var agent = body.GetProperty("agent");
        Assert.Equal("Sauna watch", agent.GetProperty("name").GetString());
        Assert.Equal("active", agent.GetProperty("status").GetString());
        Assert.Equal(24, agent.GetProperty("maxRunsPerDay").GetInt32());
        Assert.Equal(15, agent.GetProperty("maxToolCalls").GetInt32());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("lastRunUtc").ValueKind);
    }

    [Fact]
    public async Task ReadyMade_ListsEveryAgent_AndEachOnePassesTheChecks()
    {
        await using var rig = new AgentRig();
        using var client = rig.App.CreateClient();

        var list = await client.GetFromJsonAsync<JsonElement>("/api/agents/ready-made");

        var keys = list.EnumerateArray().Select(entry => entry.GetProperty("key").GetString()).ToList();
        Assert.Equal(["home-layout", "heat-model", "storage", "troubleshooter"], keys);
        foreach (var key in keys)
        {
            var response = await client.PostAsync($"/api/agents/ready-made/{key}", null);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }

    [Fact]
    public async Task ReadyMade_UnknownKey_Is404()
    {
        await using var rig = new AgentRig();
        using var client = rig.App.CreateClient();

        var response = await client.PostAsync("/api/agents/ready-made/nothing", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task ReadyMade_StorageKeeper_IsMadeWithItsToolsAndSchedule()
    {
        await using var rig = new AgentRig();
        using var client = rig.App.CreateClient();

        var response = await client.PostAsync("/api/agents/ready-made/storage", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var agent = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("agent");
        Assert.Equal("Storage keeper", agent.GetProperty("name").GetString());
        Assert.Equal("30 4 * * *", agent.GetProperty("cron").GetString());
        Assert.Equal(2, agent.GetProperty("maxRunsPerDay").GetInt32());
        Assert.Equal(20, agent.GetProperty("maxToolCalls").GetInt32());
        var tools = agent.GetProperty("tools").EnumerateArray().Select(item => item.GetString()!).ToArray();
        Assert.Equal(["get_storage", "get_memory", "suggest_memory", "disable_entity", "purge_history"], tools);
    }

    [Fact]
    public async Task ReadyMade_HeatModel_SavesItsScheduleAndTools()
    {
        await using var rig = new AgentRig();
        using var client = rig.App.CreateClient();

        var response = await client.PostAsync("/api/agents/ready-made/heat-model", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var agent = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("agent");
        Assert.Equal("Heat model", agent.GetProperty("name").GetString());
        Assert.Equal("30 2 * * *", agent.GetProperty("cron").GetString());
        var tools = agent.GetProperty("tools").EnumerateArray().Select(tool => tool.GetString()).ToList();
        Assert.Contains("write_heat_model", tools);
        Assert.Contains("get_weather_forecast", tools);
    }

    [Fact]
    public async Task Create_Refused_With400AndTheProblem()
    {
        await using var rig = new AgentRig();
        using var client = rig.App.CreateClient();

        var response = await client.PostAsJsonAsync("/api/agents", new { name = "", mission = "Watch.", scope = new { wholeHome = true } });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Give the agent a name.", body.GetProperty("error").GetString());
        Assert.Empty(await rig.Get<AgentStore>().ListAsync());
    }

    [Fact]
    public async Task Create_NamingAnAgentThatIsGone_Refused400()
    {
        await using var rig = new AgentRig();
        using var client = rig.App.CreateClient();

        var response = await client.PostAsJsonAsync("/api/agents", new
        {
            name = "Fan watch",
            mission = "Watch the fan after the sauna.",
            scope = new { wholeHome = true },
            tools = new[] { "get_states" },
            events = new[] { new { kind = "grubbling", @event = "agent_done", agentId = "gone" } }
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("The agent that starts this one no longer exists. Pick another one.", body.GetProperty("error").GetString());
        Assert.Empty(await rig.Get<AgentStore>().ListAsync());
    }

    [Fact]
    public async Task Create_RefusesAToolThatDoesNotExist()
    {
        await using var rig = new AgentRig();
        using var client = rig.App.CreateClient();

        var response = await client.PostAsJsonAsync("/api/agents", new
        {
            name = "Rocket",
            mission = "Launch.",
            scope = new { wholeHome = true },
            tools = new[] { "launch_rocket" }
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("'launch_rocket' is not a tool. Pick from the list of tools.", await ErrorOf(response));
    }

    [Fact]
    public async Task Create_RefusesATimeThatIsNotHhMm()
    {
        await using var rig = new AgentRig();
        using var client = rig.App.CreateClient();

        var response = await client.PostAsJsonAsync("/api/agents", new
        {
            name = "Late",
            mission = "Watch.",
            scope = new { wholeHome = true },
            schedule = new[] { new { at = "25:00", days = (string[]?)null } }
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("'25:00' is not a time. Use HH:mm, such as 07:00.", await ErrorOf(response));
    }

    [Fact]
    public async Task Create_RefusesAModelThatIsNotThere()
    {
        await using var rig = new AgentRig();
        using var client = rig.App.CreateClient();

        var response = await client.PostAsJsonAsync("/api/agents", new
        {
            name = "Model",
            mission = "Watch.",
            scope = new { wholeHome = true },
            modelId = "gone0001"
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("The model is not one of the AI models. Pick one from the list.", await ErrorOf(response));
    }

    [Fact]
    public async Task Update_ChangesTheAgent_AndKeepsItsStatus()
    {
        await using var rig = new AgentRig();
        var agent = AgentRig.WholeHomeAgent("get_states");
        agent.Status = AgentStatus.Paused;
        await rig.SaveAgentAsync(agent);
        using var client = rig.App.CreateClient();

        var response = await client.PutAsJsonAsync($"/api/agents/{agent.Id}", new
        {
            name = "Sauna watch",
            mission = "Watch the sauna more closely.",
            scope = new { wholeHome = true },
            tools = new[] { "get_states" }
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var stored = await rig.Get<AgentStore>().GetAsync(agent.Id);
        Assert.Equal("Watch the sauna more closely.", stored!.Mission);
        Assert.Equal(AgentStatus.Paused, stored.Status);
    }

    [Fact]
    public async Task Update_Refused_LeavesTheAgentAsItWas()
    {
        await using var rig = new AgentRig();
        var agent = AgentRig.WholeHomeAgent("get_states");
        await rig.SaveAgentAsync(agent);
        using var client = rig.App.CreateClient();

        var response = await client.PutAsJsonAsync($"/api/agents/{agent.Id}", new
        {
            name = "Sauna watch",
            mission = "",
            scope = new { wholeHome = true }
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var stored = await rig.Get<AgentStore>().GetAsync(agent.Id);
        Assert.Equal("Watch the sauna heater and say if it behaves strangely.", stored!.Mission);
    }

    [Fact]
    public async Task Update_Missing_Is404()
    {
        await using var rig = new AgentRig();
        using var client = rig.App.CreateClient();

        var response = await client.PutAsJsonAsync("/api/agents/nope0001", SaunaForm);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Delete_RemovesTheAgent_AndItsRuns()
    {
        await using var rig = new AgentRig();
        var agent = AgentRig.WholeHomeAgent("get_states");
        await rig.SaveAgentAsync(agent);
        await rig.Get<AgentRunStore>().SaveAsync(new AgentRun { AgentId = agent.Id, AgentName = agent.Name, Trigger = "Test run", TestRun = true, Status = AgentRunStatus.Done });
        using var client = rig.App.CreateClient();

        var response = await client.DeleteAsync($"/api/agents/{agent.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Null(await rig.Get<AgentStore>().GetAsync(agent.Id));
        Assert.Empty(await rig.Get<AgentRunStore>().ListAsync(agent.Id));
    }

    [Fact]
    public async Task Delete_Missing_Is404()
    {
        await using var rig = new AgentRig();
        using var client = rig.App.CreateClient();

        var response = await client.DeleteAsync("/api/agents/nope0001");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task PauseAndResume_SwitchTheStatus()
    {
        await using var rig = new AgentRig();
        var agent = AgentRig.WholeHomeAgent("get_states");
        await rig.SaveAgentAsync(agent);
        using var client = rig.App.CreateClient();

        await client.PostAsync($"/api/agents/{agent.Id}/pause", null);
        var paused = (await rig.Get<AgentStore>().GetAsync(agent.Id))!.Status;
        await client.PostAsync($"/api/agents/{agent.Id}/resume", null);
        var resumed = (await rig.Get<AgentStore>().GetAsync(agent.Id))!.Status;

        Assert.Equal(AgentStatus.Paused, paused);
        Assert.Equal(AgentStatus.Active, resumed);
    }

    [Fact]
    public async Task TestRun_WaitsForTheAnswer_AndReturnsItsSteps()
    {
        await using var rig = new AgentRig();
        rig.SetEntity("switch.floor_heat", "off");
        rig.Replies(
            FakeLlm.ToolReply(null, 1, 1, ("call_1", "get_states", "{\"entityIds\":[\"switch.floor_heat\"]}")),
            FakeLlm.ToolReply("The floor heating is off.", 1, 1));
        var agent = AgentRig.WholeHomeAgent("get_states");
        await rig.SaveAgentAsync(agent);
        using var client = rig.App.CreateClient();

        var response = await client.PostAsync($"/api/agents/{agent.Id}/run", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var run = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Test run", run.GetProperty("trigger").GetString());
        Assert.True(run.GetProperty("testRun").GetBoolean());
        Assert.Equal("done", run.GetProperty("status").GetString());
        Assert.Equal("The floor heating is off.", run.GetProperty("summary").GetString());
        var step = Assert.Single(run.GetProperty("steps").EnumerateArray());
        Assert.Equal("get_states", step.GetProperty("tool").GetString());
    }

    [Fact]
    public async Task TestRun_Missing_Is404()
    {
        await using var rig = new AgentRig();
        using var client = rig.App.CreateClient();

        var response = await client.PostAsync("/api/agents/nope0001/run", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task TestRun_Is409_WhileTheAgentIsAlreadyRunning()
    {
        await using var rig = new AgentRig();

        // The model waits at the gate, so the first run is still going when the second request comes.
        var gate = new TaskCompletionSource();
        rig.App.LlmHandler.BeforeResponse = () => gate.Task;
        rig.Replies(FakeLlm.ToolReply("Quiet.", 1, 1));
        var agent = AgentRig.WholeHomeAgent("get_states");
        await rig.SaveAgentAsync(agent);
        using var client = rig.App.CreateClient();
        var queue = rig.Get<AgentQueue>();

        var first = client.PostAsync($"/api/agents/{agent.Id}/run", null);
        await WaitUntilBusyAsync(queue, agent.Id);
        var second = await client.PostAsync($"/api/agents/{agent.Id}/run", null);
        gate.SetResult();

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        var firstResponse = await first;
        Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);
        var run = await firstResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("done", run.GetProperty("status").GetString());
        Assert.False(queue.IsBusy(agent.Id));
    }

    [Fact]
    public async Task ListRuns_NewestFirst_WithoutTheirSteps()
    {
        await using var rig = new AgentRig();
        var agent = AgentRig.WholeHomeAgent("get_states");
        await rig.SaveAgentAsync(agent);
        var runs = rig.Get<AgentRunStore>();
        await runs.SaveAsync(RunAt(agent, 1, steps: 1));
        await runs.SaveAsync(RunAt(agent, 3, steps: 2));
        using var client = rig.App.CreateClient();

        var list = await client.GetFromJsonAsync<JsonElement>($"/api/agents/{agent.Id}/runs");

        var items = list.EnumerateArray().ToList();
        Assert.Equal(2, items.Count);
        Assert.True(items[0].GetProperty("startedUtc").GetDateTimeOffset() > items[1].GetProperty("startedUtc").GetDateTimeOffset());
        Assert.False(items[0].TryGetProperty("steps", out _));
    }

    [Fact]
    public async Task GetRun_ReturnsItsSteps()
    {
        await using var rig = new AgentRig();
        var agent = AgentRig.WholeHomeAgent("get_states");
        await rig.SaveAgentAsync(agent);
        var run = RunAt(agent, 1, steps: 2);
        await rig.Get<AgentRunStore>().SaveAsync(run);
        using var client = rig.App.CreateClient();

        var body = await client.GetFromJsonAsync<JsonElement>($"/api/agents/{agent.Id}/runs/{run.Id}");

        Assert.Equal(2, body.GetProperty("steps").GetArrayLength());
    }

    [Fact]
    public async Task GetRun_Unknown_Is404()
    {
        await using var rig = new AgentRig();
        var agent = AgentRig.WholeHomeAgent("get_states");
        await rig.SaveAgentAsync(agent);
        using var client = rig.App.CreateClient();

        var response = await client.GetAsync($"/api/agents/{agent.Id}/runs/nope0001");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task List_ShowsTheNewestRunsTimeStatusAndFirstLine()
    {
        await using var rig = new AgentRig();
        var agent = AgentRig.WholeHomeAgent("get_states");
        await rig.SaveAgentAsync(agent);
        await rig.Get<AgentRunStore>().SaveAsync(new AgentRun
        {
            AgentId = agent.Id,
            AgentName = agent.Name,
            Trigger = "Scheduled 07:00",
            StartedUtc = AgentRig.MorningUtc,
            FinishedUtc = AgentRig.MorningUtc.AddSeconds(4),
            Status = AgentRunStatus.Done,
            Summary = "Heating all night.\nThe sauna is at 18 degrees."
        });
        using var client = rig.App.CreateClient();

        var list = await client.GetFromJsonAsync<JsonElement>("/api/agents");

        var item = Assert.Single(list.EnumerateArray());
        Assert.Equal("Sauna watch", item.GetProperty("agent").GetProperty("name").GetString());
        Assert.Equal(AgentRig.MorningUtc, item.GetProperty("lastRunUtc").GetDateTimeOffset());
        Assert.Equal("done", item.GetProperty("lastRunStatus").GetString());
        Assert.Equal("Heating all night.", item.GetProperty("lastRunSummary").GetString());
    }

    [Fact]
    public async Task GetOne_Unknown_Is404()
    {
        await using var rig = new AgentRig();
        using var client = rig.App.CreateClient();

        var response = await client.GetAsync("/api/agents/nope0001");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Tools_ListsEveryToolWithItsLevel()
    {
        await using var rig = new AgentRig();
        using var client = rig.App.CreateClient();

        var list = await client.GetFromJsonAsync<JsonElement>("/api/agents/tools");

        var tools = list.EnumerateArray().ToList();
        Assert.Equal(24, tools.Count);
        Assert.Equal("act", Level(tools, "purge_history"));
        Assert.Equal("read", Level(tools, "find_entities"));
        Assert.Equal("read", Level(tools, "get_weather_forecast"));
        Assert.Equal("read", Level(tools, "get_heat_model"));
        Assert.Equal("note", Level(tools, "write_heat_model"));
        Assert.Equal("read", Level(tools, "get_price_curve"));
        Assert.Equal("read", Level(tools, "get_history"));
        Assert.Equal("read", Level(tools, "get_storage"));
        Assert.Equal("note", Level(tools, "write_note"));
        Assert.Equal("say", Level(tools, "notify"));
        Assert.Equal("suggest", Level(tools, "suggest_instruction"));
        Assert.Equal("suggest", Level(tools, "suggest_memory"));
        Assert.Equal("suggest", Level(tools, "suggest_handbook"));
        Assert.Equal("act", Level(tools, "call_service"));
        Assert.Equal("act", Level(tools, "pause_instruction"));
        Assert.Equal("act", Level(tools, "resume_instruction"));
        Assert.Equal("act", Level(tools, "disable_entity"));
        Assert.All(tools, tool => Assert.False(string.IsNullOrWhiteSpace(tool.GetProperty("description").GetString())));
    }

    [Fact]
    public async Task NotifyServices_ListsTheNotifyServicesOfHomeAssistant_ByFullName_Sorted()
    {
        await using var rig = new AgentRig();
        rig.SetServices("""
            [
              { "domain": "light", "services": { "turn_on": {}, "turn_off": {} } },
              { "domain": "notify", "services": { "mobile_app_pixel": {}, "kitchen_tablet": {}, "send_message": {} } }
            ]
            """);
        using var client = rig.App.CreateClient();

        var names = await client.GetFromJsonAsync<List<string>>("/api/agents/notify-services");

        Assert.Equal(["notify.kitchen_tablet", "notify.mobile_app_pixel", "notify.send_message"], names);
    }

    [Fact]
    public async Task NotifyServices_WhenHomeAssistantFails_Is502()
    {
        await using var rig = new AgentRig();
        rig.FailServices();
        using var client = rig.App.CreateClient();

        var response = await client.GetAsync("/api/agents/notify-services");

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        var message = await ErrorOf(response);
        Assert.StartsWith("Home Assistant failed: ", message);
    }

    [Fact]
    public async Task Areas_ListsTheAreaNamesHomeAssistantHas_OnceEach_InOrder()
    {
        await using var rig = new AgentRig();
        rig.SetArea("sensor.a", "Bastustuga");
        rig.SetArea("sensor.b", "Bastustuga");
        rig.SetArea("light.c", "Altan");
        using var client = rig.App.CreateClient();

        var names = await client.GetFromJsonAsync<List<string>>("/api/agents/areas");

        Assert.Equal(["Altan", "Bastustuga"], names);
    }

    [Fact]
    public async Task EntityAreas_GivesTheRoomOfEachDevice_FromHomeAssistantsAreas()
    {
        await using var rig = new AgentRig();
        rig.SetArea("light.c", "Altan");
        using var client = rig.App.CreateClient();

        var areas = await client.GetFromJsonAsync<Dictionary<string, string>>("/api/agents/entity-areas");

        Assert.Equal("Altan", areas!["light.c"]);
    }

    static string? Level(List<JsonElement> tools, string name)
    {
        return tools.Single(tool => tool.GetProperty("name").GetString() == name).GetProperty("level").GetString();
    }

    static async Task<string?> ErrorOf(HttpResponseMessage response)
    {
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("error").GetString();
    }

    static async Task WaitUntilBusyAsync(AgentQueue queue, string agentId)
    {
        for (var attempt = 0; attempt < 500 && !queue.IsBusy(agentId); attempt++)
        {
            await Task.Delay(10);
        }

        Assert.True(queue.IsBusy(agentId));
    }

    static AgentRun RunAt(Agent agent, int hour, int steps)
    {
        var started = new DateTimeOffset(2026, 11, 6, hour, 0, 0, TimeSpan.Zero);
        return new AgentRun
        {
            AgentId = agent.Id,
            AgentName = agent.Name,
            Trigger = "Scheduled 07:00",
            StartedUtc = started,
            FinishedUtc = started.AddSeconds(4),
            Status = AgentRunStatus.Done,
            Summary = "Fine.",
            Steps = Enumerable.Range(0, steps).Select(index => new AgentStep("get_states", "{}", "{}", 3)).ToList()
        };
    }
}
