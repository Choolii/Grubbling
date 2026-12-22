using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Grubbling.HomeModel;
using Grubbling.Llm;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Web;

// The inventory over HTTP, with a fake home and a fake AI. A run goes on in the background, so the tests wait for its end.
public sealed class InventoryEndpointsTests
{
    static readonly DateTimeOffset Now = new(2026, 11, 12, 10, 0, 0, TimeSpan.Zero);

    const string StatesJson = """
        [
          { "entity_id": "switch.floor_heat", "state": "on", "attributes": { "friendly_name": "Floor heating" }, "last_changed": "2026-11-12T09:00:00+00:00", "last_updated": "2026-11-12T09:00:00+00:00" },
          { "entity_id": "light.kitchen", "state": "off", "attributes": { "friendly_name": "Kitchen light" }, "last_changed": "2026-11-12T09:00:00+00:00", "last_updated": "2026-11-12T09:00:00+00:00" },
          { "entity_id": "update.core", "state": "off", "attributes": { "friendly_name": "Core update" }, "last_changed": "2026-11-12T09:00:00+00:00", "last_updated": "2026-11-12T09:00:00+00:00" },
          { "entity_id": "sensor.outdoor_temperature", "state": "3.2", "attributes": { "friendly_name": "Outdoor temperature", "device_class": "temperature", "unit_of_measurement": "°C" }, "last_changed": "2026-11-12T09:00:00+00:00", "last_updated": "2026-11-12T09:00:00+00:00" }
        ]
        """;

    // The registry is read as one device template and one template per domain that is not noise.
    static string TemplateAnswer(string template)
    {
        if (template.Contains("namespace"))
        {
            return """["dev_floor","Floor heating","Acme","Heat 1","tuya"]""";
        }

        if (template.Contains("states.switch"))
        {
            return """["switch.floor_heat","Bathroom","dev_floor"]""";
        }

        if (template.Contains("states.light"))
        {
            return """["light.kitchen","Kitchen",null]""";
        }

        return template.Contains("states.sensor") ? """["sensor.outdoor_temperature","Garden",null]""" : string.Empty;
    }
    const string FloorHeatState = """{"entity_id":"switch.floor_heat","state":"on","attributes":{"friendly_name":"Floor heating"},"last_changed":"2026-11-12T09:00:00+00:00","last_updated":"2026-11-12T09:00:00+00:00"}""";

    const string KitchenState = """{"entity_id":"light.kitchen","state":"off","attributes":{"friendly_name":"Kitchen light"},"last_changed":"2026-11-12T09:00:00+00:00","last_updated":"2026-11-12T09:00:00+00:00"}""";

    const string FloorGroup = """{"title":"The floor heating","entityIds":["switch.floor_heat"],"mainEntityId":"switch.floor_heat","suggestion":{"room":null,"nicknames":["floor"],"canShift":true,"powerKw":1.2,"isProtected":null,"note":"Warms the bathroom floor."},"reason":"Heats the bathroom floor"}""";

    const string KitchenGroup = """{"title":"The kitchen light","entityIds":["light.kitchen"],"mainEntityId":"light.kitchen","suggestion":{"nicknames":["kitchen"]},"reason":"Lights the kitchen"}""";

    [Fact]
    public async Task Start_RunsInTheBackground_AndEndsDone_WithTheHomesGroups()
    {
        await using var factory = CreateFactory(HttpStatusCode.OK, Reply(FloorGroup));
        using var client = factory.CreateClient();

        var start = await client.PostAsync("/api/inventory/start", null);
        var view = await WaitForEndAsync(client);

        Assert.Equal(HttpStatusCode.Accepted, start.StatusCode);
        Assert.Equal("done", view.GetProperty("state").GetString());
        Assert.Equal(4, view.GetProperty("entityCount").GetInt32());
        Assert.Equal(1, view.GetProperty("noiseTotal").GetInt32());
        var group = Assert.Single(Groups(view));
        Assert.Equal("The floor heating", group.GetProperty("title").GetString());
        Assert.Equal("Bathroom", group.GetProperty("area").GetString());
        Assert.Equal("Not on this week", group.GetProperty("use").GetString());
    }

    // The page gets the groups sorted: the floor heating has a power to look at, the kitchen light only a nickname. The facts
    // stay in the run, and so does the second copy of the groups.
    [Fact]
    public async Task GetInventory_SplitsTheGroupsIntoFocusAndRest_AndLeavesTheFactsOut()
    {
        await using var factory = CreateFactory(HttpStatusCode.OK, Reply(FloorGroup, KitchenGroup));
        using var client = factory.CreateClient();

        await client.PostAsync("/api/inventory/start", null);
        var view = await WaitForEndAsync(client);

        var focus = Assert.Single(view.GetProperty("focus").EnumerateArray());
        Assert.Equal(0, focus.GetProperty("index").GetInt32());
        Assert.Equal("The floor heating", focus.GetProperty("group").GetProperty("title").GetString());
        var rest = Assert.Single(view.GetProperty("rest").EnumerateArray());
        Assert.Equal(1, rest.GetProperty("index").GetInt32());
        Assert.Empty(view.GetProperty("decided").EnumerateArray());
        Assert.Empty(view.GetProperty("outages").EnumerateArray());
        Assert.Equal(2, view.GetProperty("groupCount").GetInt32());
        Assert.Equal(2, view.GetProperty("openCount").GetInt32());
        Assert.False(view.TryGetProperty("facts", out _));
        Assert.False(view.TryGetProperty("groups", out _));
    }

    // 25 switches went unavailable together. The view says so once, and the AI's concern about one of them is dropped.
    [Fact]
    public async Task Start_ReportsAnOutage_MarksItForTheAi_AndDropsConcernsAboutIt()
    {
        var states = string.Join(",", Enumerable.Range(0, 25).Select(number =>
            $$"""{"entity_id":"switch.pump_{{number}}","state":"unavailable","attributes":{"friendly_name":"Pump {{number}}"},"last_changed":"2026-11-12T04:11:00+00:00","last_updated":"2026-11-12T04:11:00+00:00"}"""));
        const string reply = """{"groups":[],"concerns":[{"entityIds":["switch.pump_3"],"text":"Pump 3 is unavailable."}],"questions":[]}""";
        await using var factory = CreateFactory("[" + states + "]", HttpStatusCode.OK, reply);
        using var client = factory.CreateClient();

        await client.PostAsync("/api/inventory/start", null);
        var view = await WaitForEndAsync(client);

        var outage = Assert.Single(view.GetProperty("outages").EnumerateArray()).GetString();
        Assert.StartsWith("25 entities went unavailable at 05:11 today and have not come back: other 25.", outage);
        Assert.Empty(view.GetProperty("concerns").EnumerateArray());
        Assert.Contains("in outage since 05:11 today", factory.LlmHandler.Body);
        Assert.Contains("went unavailable at 05:11 today", factory.LlmHandler.Body);
    }

    [Fact]
    public async Task GetInventory_IsNever_BeforeAnyRun_AndSaysTheAiIsReady()
    {
        await using var factory = CreateFactory(HttpStatusCode.OK, Reply(FloorGroup));
        using var client = factory.CreateClient();

        var view = await client.GetFromJsonAsync<JsonElement>("/api/inventory");

        Assert.Equal("never", view.GetProperty("state").GetString());
        Assert.True(view.GetProperty("aiReady").GetBoolean());
    }

    [Fact]
    public async Task Start_Returns409_WhileARunIsGoing()
    {
        await using var factory = CreateFactory(HttpStatusCode.OK, Reply(FloorGroup));
        using var client = factory.CreateClient();
        factory.LlmHandler.NeverAnswers = true;

        await client.PostAsync("/api/inventory/start", null);
        await WaitUntilAsync(client, "running");
        var second = await client.PostAsync("/api/inventory/start", null);

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }

    [Fact]
    public async Task Start_Returns409_WithTheSameMessageAsDrafting_WhenNoAiIsSetUp()
    {
        await using var factory = CreateFactory(HttpStatusCode.OK, Reply(FloorGroup));
        using var client = factory.CreateClient();
        var providers = factory.Services.GetRequiredService<ProviderStore>();
        var model = await providers.GetForJobAsync(AiJob.Draft);
        await providers.DeleteModelAsync(model!.Id);

        var response = await client.PostAsync("/api/inventory/start", null);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(NoAiProviderException.NotSetUpMessage, body.GetProperty("error").GetString());
    }

    // A call that the device history cannot answer leaves the device without a use line, and the run still ends.
    [Fact]
    public async Task Start_StillEndsDone_WhenAHistoryCallFails()
    {
        await using var factory = CreateFactory(HttpStatusCode.InternalServerError, Reply(FloorGroup));
        using var client = factory.CreateClient();

        await client.PostAsync("/api/inventory/start", null);
        var view = await WaitForEndAsync(client);

        Assert.Equal("done", view.GetProperty("state").GetString());
        var group = Assert.Single(Groups(view));
        Assert.Equal(JsonValueKind.Null, group.GetProperty("use").ValueKind);
    }

    [Fact]
    public async Task Start_EndsFailed_WithTheReason_WhenTheAiAnswersTwiceWithNonsense()
    {
        await using var factory = CreateFactory(HttpStatusCode.OK, "not json", "still not json");
        using var client = factory.CreateClient();

        await client.PostAsync("/api/inventory/start", null);
        var view = await WaitForEndAsync(client);

        Assert.Equal("failed", view.GetProperty("state").GetString());
        Assert.Contains("could not be used", view.GetProperty("problem").GetString());
    }

    [Fact]
    public async Task Approve_MergesTheSuggestion_AndKeepsTheUsersOwnFields()
    {
        await using var factory = CreateFactory(HttpStatusCode.OK, Reply(FloorGroup));
        using var client = factory.CreateClient();
        await factory.Services.GetRequiredService<HomeStore>().SaveProfileAsync(
            new DeviceProfile { EntityId = "switch.floor_heat", Nicknames = ["bathroom heat"], PowerKw = 2.5m, Notes = "Our floor." });
        await client.PostAsync("/api/inventory/start", null);
        await WaitForEndAsync(client);

        var response = await client.PostAsync("/api/inventory/groups/0/approve", null);
        var profile = await FloorProfileAsync(factory);
        var view = await client.GetFromJsonAsync<JsonElement>("/api/inventory");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("bathroom heat, floor", string.Join(", ", profile.Nicknames));
        Assert.Equal(2.5m, profile.PowerKw);
        Assert.True(profile.CanShift);
        Assert.Equal("Our floor.\nWarms the bathroom floor.", profile.Notes);
        Assert.True(Assert.Single(Groups(view)).GetProperty("approved").GetBoolean());
    }

    [Fact]
    public async Task Approve_Returns409_WhenTheGroupIsAlreadyApproved()
    {
        await using var factory = CreateFactory(HttpStatusCode.OK, Reply(FloorGroup));
        using var client = factory.CreateClient();
        await client.PostAsync("/api/inventory/start", null);
        await WaitForEndAsync(client);
        await client.PostAsync("/api/inventory/groups/0/approve", null);

        var second = await client.PostAsync("/api/inventory/groups/0/approve", null);

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }

    [Fact]
    public async Task Approve_Returns404_ForAGroupThatIsNotThere()
    {
        await using var factory = CreateFactory(HttpStatusCode.OK, Reply(FloorGroup));
        using var client = factory.CreateClient();
        await client.PostAsync("/api/inventory/start", null);
        await WaitForEndAsync(client);

        var response = await client.PostAsync("/api/inventory/groups/5/approve", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task ApproveAll_SavesEveryPendingGroup()
    {
        await using var factory = CreateFactory(HttpStatusCode.OK, Reply(FloorGroup, KitchenGroup));
        using var client = factory.CreateClient();
        await client.PostAsync("/api/inventory/start", null);
        await WaitForEndAsync(client);

        var response = await client.PostAsync("/api/inventory/approve-all", null);
        var view = await client.GetFromJsonAsync<JsonElement>("/api/inventory");
        var home = await factory.Services.GetRequiredService<HomeStore>().LoadAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.All(Groups(view), group => Assert.True(group.GetProperty("approved").GetBoolean()));
        Assert.Equal(2, home.Devices.Count);
        Assert.Contains(home.Devices, device => device.EntityId == "light.kitchen" && device.Nicknames.Contains("kitchen"));
    }

    [Fact]
    public async Task Dismiss_MarksTheGroup_AndWritesNothingToTheDevice()
    {
        await using var factory = CreateFactory(HttpStatusCode.OK, Reply(FloorGroup));
        using var client = factory.CreateClient();
        await client.PostAsync("/api/inventory/start", null);
        await WaitForEndAsync(client);

        var response = await client.PostAsync("/api/inventory/groups/0/dismiss", null);
        var view = await client.GetFromJsonAsync<JsonElement>("/api/inventory");
        var home = await factory.Services.GetRequiredService<HomeStore>().LoadAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var group = Assert.Single(Groups(view));
        Assert.True(group.GetProperty("dismissed").GetBoolean());
        Assert.False(group.GetProperty("approved").GetBoolean());
        Assert.Empty(home.Devices);
    }

    // The answer gives a new result. The group the user approved stays, and the AI's copy of it is dropped.
    [Fact]
    public async Task Answer_GivesANewResult_AndKeepsTheApprovals()
    {
        await using var factory = CreateFactory(HttpStatusCode.OK, ReplyWithQuestion(FloorGroup), Reply(FloorGroup, KitchenGroup));
        using var client = factory.CreateClient();
        await client.PostAsync("/api/inventory/start", null);
        await WaitForEndAsync(client);
        await client.PostAsync("/api/inventory/groups/0/approve", null);

        var response = await client.PostAsJsonAsync("/api/inventory/answer", new { text = "The floor heat is on the plugs." });
        var view = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var groups = Groups(view).ToList();
        Assert.Equal(2, groups.Count);
        Assert.Equal("The floor heating", groups[0].GetProperty("title").GetString());
        Assert.True(groups[0].GetProperty("approved").GetBoolean());
        Assert.Equal("The kitchen light", groups[1].GetProperty("title").GetString());
        Assert.False(groups[1].GetProperty("approved").GetBoolean());
        Assert.Equal("The floor heat is on the plugs.", Assert.Single(view.GetProperty("answers").EnumerateArray()).GetProperty("text").GetString());
    }

    [Fact]
    public async Task Answer_Returns409_BeforeAnyRunIsDone()
    {
        await using var factory = CreateFactory(HttpStatusCode.OK, Reply(FloorGroup));
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/inventory/answer", new { text = "Hello" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Answer_Returns400_WhenTheTextIsBlank()
    {
        await using var factory = CreateFactory(HttpStatusCode.OK, Reply(FloorGroup));
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/inventory/answer", new { text = "   " });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // The inventory only reads. It asks for the states, templates and history, and never posts a service call or a config.
    [Fact]
    public async Task Start_OnlyReadsHomeAssistant_AndSkipsTheNoiseDomains()
    {
        await using var factory = CreateFactory(HttpStatusCode.OK, Reply(FloorGroup));
        using var client = factory.CreateClient();

        await client.PostAsync("/api/inventory/start", null);
        await WaitForEndAsync(client);

        var calls = factory.HomeHandler.Calls;
        Assert.DoesNotContain(calls, call => call.StartsWith("POST") && call != "POST /api/template");
        Assert.DoesNotContain(factory.HomeHandler.Bodies, body => body.Contains("states.update"));
        Assert.Contains(factory.HomeHandler.Bodies, body => body.Contains("states.switch"));
    }

    [Fact]
    public async Task Approve_NeverOverwritesTheUsersOwnNoToProtection()
    {
        const string protectedGroup = """{"title":"The floor heating","entityIds":["switch.floor_heat"],"mainEntityId":"switch.floor_heat","suggestion":{"isProtected":true},"reason":"Never switch off"}""";
        await using var factory = CreateFactory(HttpStatusCode.OK, Reply(protectedGroup));
        using var client = factory.CreateClient();
        await factory.Services.GetRequiredService<HomeStore>().SaveProfileAsync(
            new DeviceProfile { EntityId = "switch.floor_heat", IsProtected = false });
        await client.PostAsync("/api/inventory/start", null);
        await WaitForEndAsync(client);

        await client.PostAsync("/api/inventory/groups/0/approve", null);

        Assert.False((await FloorProfileAsync(factory)).IsProtected);
    }

    // A dismissed group stays dismissed after an answer, and the AI is not sent what the user has already decided.
    [Fact]
    public async Task Answer_KeepsDismissedGroups_AndSendsOnlyTheOpenOnes()
    {
        await using var factory = CreateFactory(HttpStatusCode.OK, Reply(FloorGroup, KitchenGroup), Reply(FloorGroup, KitchenGroup));
        using var client = factory.CreateClient();
        await client.PostAsync("/api/inventory/start", null);
        await WaitForEndAsync(client);
        await client.PostAsync("/api/inventory/groups/0/approve", null);
        await client.PostAsync("/api/inventory/groups/1/dismiss", null);

        var response = await client.PostAsJsonAsync("/api/inventory/answer", new { text = "Fine." });
        var view = await response.Content.ReadFromJsonAsync<JsonElement>();

        var groups = Groups(view).ToList();
        Assert.Equal(2, groups.Count);
        Assert.True(groups[1].GetProperty("dismissed").GetBoolean());
        Assert.DoesNotContain("light.kitchen", factory.LlmHandler.Body);
        Assert.DoesNotContain("switch.floor_heat", factory.LlmHandler.Body);
    }
    // A first result that asks about the kitchen light, so an answer may regroup it.
    static string ReplyWithQuestion(string group)
    {
        return "{\"groups\":[" + group + "],\"concerns\":[],\"questions\":[{\"entityIds\":[\"light.kitchen\"],\"text\":\"What is this light?\"}]}";
    }
    static string Reply(params string[] groups)
    {
        return "{\"groups\":[" + string.Join(",", groups) + "],\"concerns\":[],\"questions\":[]}";
    }

    // Every group of the view, in the order of the run: the ones worth a look, the folded ones and the decided ones are
    // merged by their index.
    static List<JsonElement> Groups(JsonElement view)
    {
        return view.GetProperty("focus").EnumerateArray()
            .Concat(view.GetProperty("rest").EnumerateArray())
            .Concat(view.GetProperty("decided").EnumerateArray())
            .OrderBy(item => item.GetProperty("index").GetInt32())
            .Select(item => item.GetProperty("group"))
            .ToList();
    }

    static async Task<DeviceProfile> FloorProfileAsync(GrubblingAppFactory factory)
    {
        var home = await factory.Services.GetRequiredService<HomeStore>().LoadAsync();
        return home.Devices.Single(device => device.EntityId == "switch.floor_heat");
    }

    static async Task<JsonElement> WaitForEndAsync(HttpClient client)
    {
        for (var attempt = 0; attempt < 500; attempt++)
        {
            var view = await client.GetFromJsonAsync<JsonElement>("/api/inventory");
            if (view.GetProperty("state").GetString() != "running")
            {
                return view;
            }

            await Task.Delay(10);
        }

        throw new TimeoutException("The inventory run did not end in time.");
    }

    static async Task WaitUntilAsync(HttpClient client, string state)
    {
        for (var attempt = 0; attempt < 500; attempt++)
        {
            var view = await client.GetFromJsonAsync<JsonElement>("/api/inventory");
            if (view.GetProperty("state").GetString() == state)
            {
                return;
            }

            await Task.Delay(10);
        }

        throw new TimeoutException($"The inventory never reached '{state}'.");
    }

    // The fake home has one switch, one light, a noisy update and an outdoor sensor. The history of the switch can be
    // made to fail, to check that a run goes on without it.
    static GrubblingAppFactory CreateFactory(HttpStatusCode historyStatus, params string[] modelTexts)
    {
        return CreateFactory(StatesJson, historyStatus, modelTexts);
    }

    static GrubblingAppFactory CreateFactory(string states, HttpStatusCode historyStatus, params string[] modelTexts)
    {
        var factory = new GrubblingAppFactory(HttpStatusCode.OK, states)
        {
            Time = new ManualTimeProvider(Now),
            HomeAnswer = home => HomeAnswer(home, historyStatus, states)
        };
        factory.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(modelTexts));
        return factory;
    }

    static (HttpStatusCode Status, string Body) HomeAnswer(FakeHttpHandler home, HttpStatusCode historyStatus, string states)
    {
        if (home.Path == "/api/template")
        {
            return (HttpStatusCode.OK, TemplateAnswer(home.Body));
        }

        if (home.Path.StartsWith("/api/history/period/"))
        {
            return (historyStatus, historyStatus == HttpStatusCode.OK ? "[]" : "boom");
        }

        return home.Path switch
        {
            "/api/config" => (HttpStatusCode.OK, "{\"time_zone\":\"Europe/Stockholm\"}"),
            "/api/states/switch.floor_heat" => (HttpStatusCode.OK, FloorHeatState),
            "/api/states/light.kitchen" => (HttpStatusCode.OK, KitchenState),
            _ => (HttpStatusCode.OK, states)
        };
    }
}



