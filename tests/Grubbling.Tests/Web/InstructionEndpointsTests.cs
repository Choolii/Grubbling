using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Grubbling.Executor;
using Grubbling.HomeModel;
using Grubbling.Llm;
using Grubbling.Rules;
using Grubbling.Settings;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Web;

public sealed class InstructionEndpointsTests
{
    [Fact]
    public async Task Create_ThenActivate_ReturnsReadyThenActive()
    {
        await using var factory = CreateFactory(DraftReplies.FloorHeatRule);
        using var client = factory.CreateClient();

        var created = await client.PostAsJsonAsync("/api/instructions", new { text = "Floor heat on at 06:30" });
        var instruction = await created.Content.ReadFromJsonAsync<JsonElement>();
        var id = instruction.GetProperty("id").GetString();
        var activated = await client.PostAsync($"/api/instructions/{id}/activate", null);
        var active = await activated.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        Assert.Equal("ready", instruction.GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.OK, activated.StatusCode);
        Assert.Equal("active", active.GetProperty("status").GetString());
    }

    // The older instruction is active. The merge pauses it, drafts both texts into it, and deletes the newer one.
    [Fact]
    public async Task Merge_PutsTheNewerIntoTheActiveOlder_AndDeletesTheNewer()
    {
        await using var factory = CreateFactory(DraftReplies.FloorHeatRule, DraftReplies.FloorHeatRule, DraftReplies.FloorHeatRule);
        using var client = factory.CreateClient();
        var older = await CreateInstructionAsync(client, "Floor heat on at 06:30");
        await client.PostAsync($"/api/instructions/{older}/activate", null);
        var newer = await CreateInstructionAsync(client, "Floor heat on at 07:00");
        var page = await client.GetFromJsonAsync<JsonElement>($"/api/instructions/{newer}");

        var merged = await client.PostAsJsonAsync($"/api/instructions/{newer}/merge", new { intoId = older });
        var body = await merged.Content.ReadFromJsonAsync<JsonElement>();
        var gone = await client.GetAsync($"/api/instructions/{newer}");

        Assert.Equal(older, page.GetProperty("sameDevice")[0].GetProperty("id").GetString());
        Assert.Equal(HttpStatusCode.OK, merged.StatusCode);
        Assert.Equal(older, body.GetProperty("id").GetString());
        Assert.Equal("ready", body.GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);
    }

    [Fact]
    public async Task GoalWarnings_VanishAsSoonAsTheDeviceIsSaved()
    {
        await using var factory = CreateFactory(DraftReplies.WaterHeaterGoal);
        using var client = factory.CreateClient();
        var id = await CreateInstructionAsync(client, "Heat the water before 06:30");
        var before = await WarningsOfAsync(client, id);

        var saved = await client.PutAsJsonAsync("/api/home/devices/switch.water_heater", new { entityId = "switch.water_heater", canShift = true, powerKw = 2.0 });
        var after = await WarningsOfAsync(client, id);

        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        Assert.Equal(2, before.Count);
        Assert.Empty(after);
    }

    const string FloorHeatStateJson = """{"entity_id":"switch.floor_heat","state":"off","attributes":{"friendly_name":"Floor heating"},"last_changed":"2026-11-06T06:30:00+00:00"}""";

    const string WaterHeaterStateJson ="""{"entity_id":"switch.water_heater","state":"off","attributes":{"friendly_name":"Water heater"},"last_changed":"2026-11-06T06:30:00+00:00"}""";

    [Fact]
    public async Task GoalOnADeviceNotInTheHome_ShowsItsProblem_ButNoDeviceWarnings()
    {
        await using var factory = CreateFactory(DraftReplies.GoalForMissingDevice);
        using var client = factory.CreateClient();
        var id = await CreateInstructionAsync(client, "Heat the tank before 06:30");

        var instruction = await client.GetFromJsonAsync<JsonElement>($"/api/instructions/{id}");
        var problems = instruction.GetProperty("problems").EnumerateArray().Select(problem => problem.GetString()!).ToList();

        Assert.Contains(problems, problem => problem.Contains("switch.tank is not a device in your home."));
        Assert.Empty(await WarningsOfAsync(client, id));
    }

    [Fact]
    public async Task ProtectingADevice_PausesItsActiveRule_AndLogsWhy()
    {
        await using var factory = CreateFactory(DraftReplies.FloorHeatRule);
        using var client = factory.CreateClient();
        var id = await CreateInstructionAsync(client, "Floor heat on at 06:30");
        await client.PostAsync($"/api/instructions/{id}/activate", null);

        var saved = await client.PutAsJsonAsync("/api/home/devices/switch.floor_heat", new { entityId = "switch.floor_heat", isProtected = true });
        var instruction = await client.GetFromJsonAsync<JsonElement>($"/api/instructions/{id}");
        var entries = await factory.Services.GetRequiredService<ActionLog>().ListAsync(10);

        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        Assert.Equal("paused", instruction.GetProperty("status").GetString());
        var entry = Assert.Single(entries, logged => logged.Kind == LogKinds.Paused);
        Assert.Equal("Paused \"Turn the floor heat on at 06:30.\" because Floor heating is now protected.", entry.Message);
    }

    [Fact]
    public async Task ProtectingADevice_PausesItsActiveGoal_AndLogsWhy()
    {
        await using var factory = CreateFactory(DraftReplies.WaterHeaterGoal);
        using var client = factory.CreateClient();
        var id = await CreateInstructionAsync(client, "Heat the water before 06:30");
        await client.PostAsync($"/api/instructions/{id}/activate", null);

        await client.PutAsJsonAsync("/api/home/devices/switch.water_heater", new { entityId = "switch.water_heater", isProtected = true });
        var instruction = await client.GetFromJsonAsync<JsonElement>($"/api/instructions/{id}");
        var entries = await factory.Services.GetRequiredService<ActionLog>().ListAsync(10);

        Assert.Equal("paused", instruction.GetProperty("status").GetString());
        var entry = Assert.Single(entries, logged => logged.Kind == LogKinds.Paused);
        Assert.Equal("Paused \"Heat the water before 06:30.\" because Water heater is now protected.", entry.Message);
    }

    [Fact]
    public async Task ProtectingADevice_PausesItsActiveAdjustment_AndLogsWhy()
    {
        await using var factory = CreateFactory(DraftReplies.FloorHeatRule);
        using var client = factory.CreateClient();
        var adjustment = new Instruction
        {
            Text = "Lower the floor heat when electricity is expensive",
            Summary = "Lower the floor heat when electricity is expensive.",
            Status = InstructionStatus.Active,
            Adjustment = new Adjustment { EntityId = "switch.floor_heat", MinValue = 17, MaxValue = 21, Intent = "Save money." }
        };
        await factory.Services.GetRequiredService<InstructionStore>().SaveAsync(adjustment);

        await client.PutAsJsonAsync("/api/home/devices/switch.floor_heat", new { entityId = "switch.floor_heat", isProtected = true });
        var instruction = await client.GetFromJsonAsync<JsonElement>($"/api/instructions/{adjustment.Id}");
        var entries = await factory.Services.GetRequiredService<ActionLog>().ListAsync(10);

        Assert.Equal("paused", instruction.GetProperty("status").GetString());
        var entry = Assert.Single(entries, logged => logged.Kind == LogKinds.Paused);
        Assert.Equal("Paused \"Lower the floor heat when electricity is expensive.\" because Floor heating is now protected.", entry.Message);
    }

    // The sync pass checks protection too, so a rule is paused even when its profile was saved some other way.
    [Fact]
    public async Task SyncProtectionCheck_PausesARule_WhoseDeviceIsProtectedWithoutTheEndpoint()
    {
        await using var factory = CreateFactory(DraftReplies.FloorHeatRule);
        using var client = factory.CreateClient();
        var id = await CreateInstructionAsync(client, "Floor heat on at 06:30");
        await client.PostAsync($"/api/instructions/{id}/activate", null);
        await factory.Services.GetRequiredService<HomeStore>()
            .SaveProfileAsync(new DeviceProfile { EntityId = "switch.floor_heat", IsProtected = true });

        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<ProtectionPauses>().PauseProtectedAsync();
        }

        var instruction = await client.GetFromJsonAsync<JsonElement>($"/api/instructions/{id}");
        Assert.Equal("paused", instruction.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Answer_TurnsNeedsInfoIntoReady()
    {
        await using var factory = CreateFactory(DraftReplies.OneQuestion, DraftReplies.FloorHeatRule);
        using var client = factory.CreateClient();
        var id = await CreateInstructionAsync(client, "Heat the floor");

        var answered = await client.PostAsJsonAsync($"/api/instructions/{id}/answer", new { answer = "The floor one" });
        var body = await answered.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(HttpStatusCode.OK, answered.StatusCode);
        Assert.Equal("ready", body.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Redraft_ReplacesTextAndDraftsAgain()
    {
        await using var factory = CreateFactory(DraftReplies.OneQuestion, DraftReplies.FloorHeatRule);
        using var client = factory.CreateClient();
        var id = await CreateInstructionAsync(client, "Heat the floor");

        var redrafted = await client.PostAsJsonAsync($"/api/instructions/{id}/redraft", new { text = "Floor heat on at 06:30" });
        var body = await redrafted.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(HttpStatusCode.OK, redrafted.StatusCode);
        Assert.Equal("Floor heat on at 06:30", body.GetProperty("text").GetString());
        Assert.Equal("ready", body.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Pause_MovesActiveToPaused()
    {
        await using var factory = CreateFactory(DraftReplies.FloorHeatRule);
        using var client = factory.CreateClient();
        var id = await CreateInstructionAsync(client, "Floor heat on at 06:30");
        await client.PostAsync($"/api/instructions/{id}/activate", null);

        var paused = await client.PostAsync($"/api/instructions/{id}/pause", null);
        var body = await paused.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(HttpStatusCode.OK, paused.StatusCode);
        Assert.Equal("paused", body.GetProperty("status").GetString());
    }

    [Fact]
    public async Task GetInstruction_Returns404_ForUnknownId()
    {
        await using var factory = CreateFactory(DraftReplies.FloorHeatRule);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/instructions/missing1");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Activate_Returns404_ForUnknownId()
    {
        await using var factory = CreateFactory(DraftReplies.FloorHeatRule);
        using var client = factory.CreateClient();

        var response = await client.PostAsync("/api/instructions/missing1/activate", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Activate_Returns409_WhileWaitingForAnswers()
    {
        await using var factory = CreateFactory(DraftReplies.OneQuestion);
        using var client = factory.CreateClient();
        var id = await CreateInstructionAsync(client, "Heat it in the morning");

        var response = await client.PostAsync($"/api/instructions/{id}/activate", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Create_Returns400_WhenTextIsBlank(string text)
    {
        await using var factory = CreateFactory(DraftReplies.FloorHeatRule);
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/instructions", new { text });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Create_Returns400_WhenTextIsLongerThanTheLimit()
    {
        await using var factory = CreateFactory(DraftReplies.FloorHeatRule);
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/instructions", new { text = new string('x', InstructionLimit + 1) });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Create_Returns503AndSavesNothing_WhenLlmIsNotConfigured()
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, InstructionRig.HomeStates)
        {
            ChangeSettings = settings => settings.LlmModel = string.Empty
        };
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/instructions", new { text = "Floor heat on at 06:30" });
        var list = await client.GetFromJsonAsync<JsonElement>("/api/instructions");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Empty(list.EnumerateArray());
    }

    [Fact]
    public async Task Delete_Returns204_ThenNotFound()
    {
        await using var factory = CreateFactory(DraftReplies.FloorHeatRule);
        using var client = factory.CreateClient();
        var id = await CreateInstructionAsync(client, "Floor heat on at 06:30");

        var deleted = await client.DeleteAsync($"/api/instructions/{id}");
        var deletedAgain = await client.DeleteAsync($"/api/instructions/{id}");

        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, deletedAgain.StatusCode);
    }

    [Fact]
    public async Task Create_Returns503_WhenTheOnlyModelIsDeleted()
    {
        await using var factory = CreateFactory(DraftReplies.FloorHeatRule);
        using var client = factory.CreateClient();
        var providers = factory.Services.GetRequiredService<ProviderStore>();
        var onlyModel = await providers.GetForJobAsync(AiJob.Draft);
        await providers.DeleteModelAsync(onlyModel!.Id);

        var response = await client.PostAsJsonAsync("/api/instructions", new { text = "Floor heat on at 06:30" });

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task Create_DraftsWithTheDraftingModel_NotTheLearningModel()
    {
        await using var factory = CreateFactory(DraftReplies.FloorHeatRule);
        using var client = factory.CreateClient();
        var providers = factory.Services.GetRequiredService<ProviderStore>();
        var learning = await providers.AddProviderWithModelAsync("Learn", "http://learn.test/v1", "learn-model");
        var draft = await providers.GetForJobAsync(AiJob.Draft);
        await providers.SetJobsAsync(draft!.Id, learning.Id);

        var response = await client.PostAsJsonAsync("/api/instructions", new { text = "Floor heat on at 06:30" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("\"model\":\"test-model\"", factory.LlmHandler.Body);
        Assert.DoesNotContain("learn-model", factory.LlmHandler.Body);
    }

    [Fact]
    public async Task Create_SetsDraftedBy_ToTheDraftingModel()
    {
        await using var factory = CreateFactory(DraftReplies.FloorHeatRule);
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/instructions", new { text = "Floor heat on at 06:30" });
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal("From configuration · test-model", body.GetProperty("draftedBy").GetString());
    }

    [Fact]
    public async Task Create_WithProviderId_UsesThatModelsAddressAndName()
    {
        await using var factory = CreateFactory(DraftReplies.FloorHeatRule);
        using var client = factory.CreateClient();
        var providers = factory.Services.GetRequiredService<ProviderStore>();
        var other = await providers.AddProviderWithModelAsync("Other", "http://other.test/v1", "other-model");

        var response = await client.PostAsJsonAsync("/api/instructions", new { text = "Floor heat on at 06:30", providerId = other.Id });
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Other · other-model", body.GetProperty("draftedBy").GetString());
        Assert.Contains("\"model\":\"other-model\"", factory.LlmHandler.Body);
    }

    [Fact]
    public async Task Create_Returns400_WhenProviderIdIsUnknown()
    {
        await using var factory = CreateFactory(DraftReplies.FloorHeatRule);
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/instructions", new { text = "Floor heat on at 06:30", providerId = "missing1" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Create_Returns504_WhenTheProviderTimesOut()
    {
        // The provider's timeout is shortened to the minimum, and the fake model never answers.
        await using var factory = CreateFactory(DraftReplies.FloorHeatRule);
        using var client = factory.CreateClient();
        await factory.UseDefaultProviderTimeoutAsync(5);
        factory.LlmHandler.NeverAnswers = true;

        var response = await client.PostAsJsonAsync("/api/instructions", new { text = "Floor heat on at 06:30" });

        Assert.Equal(HttpStatusCode.GatewayTimeout, response.StatusCode);
    }

    [Fact]
    public async Task GetInstruction_SendsTheFollowUpOnly_NotTheStoredConversation()
    {
        await using var factory = CreateFactory(DraftReplies.OneQuestion, DraftReplies.FloorHeatRule);
        using var client = factory.CreateClient();
        var id = await CreateInstructionAsync(client, "Heat the floor");
        await client.PostAsJsonAsync($"/api/instructions/{id}/answer", new { answer = "The floor one" });

        var instruction = await client.GetFromJsonAsync<JsonElement>($"/api/instructions/{id}");
        var lines = instruction.GetProperty("conversationLines").EnumerateArray().ToList();

        Assert.False(instruction.TryGetProperty("conversation", out _));
        Assert.Equal(2, lines.Count);
        Assert.Equal("ai", lines[0].GetProperty("speaker").GetString());
        Assert.Equal("Which heater do you mean?", lines[0].GetProperty("text").GetString());
        Assert.Equal("you", lines[1].GetProperty("speaker").GetString());
        Assert.Equal("The floor one", lines[1].GetProperty("text").GetString());
    }

    [Fact]
    public async Task ListInstructions_DoesNotSendTheStoredConversation()
    {
        await using var factory = CreateFactory(DraftReplies.FloorHeatRule);
        using var client = factory.CreateClient();
        await CreateInstructionAsync(client, "Heat the floor");

        var list = await client.GetFromJsonAsync<JsonElement>("/api/instructions");
        var first = list.EnumerateArray().Single();

        Assert.False(first.TryGetProperty("conversation", out _));
        Assert.Equal("Heat the floor", first.GetProperty("text").GetString());
    }

    [Fact]
    public async Task Automation_IsTheRuleAutomation_InDryRun_WhenDryRunIsOn()
    {
        await using var factory = CreateFactory(DraftReplies.FloorHeatRule);
        using var client = factory.CreateClient();
        var id = await CreateInstructionAsync(client, "Floor heat on at 06:30");

        var response = await client.GetAsync($"/api/instructions/{id}/automation");
        var automation = await response.Content.ReadFromJsonAsync<JsonElement>();
        var action = automation.GetProperty("actions")[0];

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal($"grubbling_{id}", automation.GetProperty("id").GetString());
        Assert.Equal("logbook.log", action.GetProperty("action").GetString());
    }

    [Fact]
    public async Task Automation_IsTheRuleAutomation_WithTheRealAction_WhenDryRunIsOff()
    {
        await using var factory = CreateFactory(settings => settings.DryRun = false, DraftReplies.FloorHeatRule);
        using var client = factory.CreateClient();
        var id = await CreateInstructionAsync(client, "Floor heat on at 06:30");

        var response = await client.GetAsync($"/api/instructions/{id}/automation");
        var action = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("actions")[0];

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("switch.turn_on", action.GetProperty("action").GetString());
        Assert.Equal("switch.floor_heat", action.GetProperty("target").GetProperty("entity_id").GetString());
    }

    [Fact]
    public async Task Automation_Returns404_ForAGoal()
    {
        await using var factory = CreateFactory(DraftReplies.WaterHeaterGoal);
        using var client = factory.CreateClient();
        var id = await CreateInstructionAsync(client, "Heat the water before 06:30");

        var response = await client.GetAsync($"/api/instructions/{id}/automation");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Automation_Returns409_ForARuleThatCannotBeBuilt()
    {
        await using var factory = CreateFactory(DraftReplies.FloorHeatRule);
        using var client = factory.CreateClient();
        var broken = new Instruction
        {
            Text = "A rule with no trigger",
            Status = InstructionStatus.Invalid,
            Rule = new Rule { Actions = [new RuleAction { Service = "switch.turn_on", EntityId = "switch.floor_heat" }] }
        };
        await factory.Services.GetRequiredService<InstructionStore>().SaveAsync(broken);

        var response = await client.GetAsync($"/api/instructions/{broken.Id}/automation");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    // The same limit as InstructionService.MaxTextLength. Written out here so a test failure names the number.
    const int InstructionLimit = 3000;

    static async Task<string?> CreateInstructionAsync(HttpClient client, string text)
    {
        var response = await client.PostAsJsonAsync("/api/instructions", new { text });
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("id").GetString();
    }

    static async Task<List<string>> WarningsOfAsync(HttpClient client, string? id)
    {
        var instruction = await client.GetFromJsonAsync<JsonElement>($"/api/instructions/{id}");
        return instruction.GetProperty("warnings").EnumerateArray().Select(warning => warning.GetString()!).ToList();
    }

    static GrubblingAppFactory CreateFactory(params string[] modelTexts)
    {
        return CreateFactory(null, modelTexts);
    }

    static GrubblingAppFactory CreateFactory(Action<GrubblingSettings>? changeSettings, params string[] modelTexts)
    {
        var routes = new Dictionary<string, FakeRoute>
        {
            ["/api/template"] = new FakeRoute(HttpStatusCode.OK, "[\"switch.floor_heat\",\"Bathroom\"]"),
            ["/api/config"] = new FakeRoute(HttpStatusCode.OK, "{\"time_zone\":\"Europe/Stockholm\"}"),
            ["/api/states/switch.water_heater"] = new FakeRoute(HttpStatusCode.OK, WaterHeaterStateJson),
            ["/api/states/switch.floor_heat"] = new FakeRoute(HttpStatusCode.OK, FloorHeatStateJson)
        };

        var factory = new GrubblingAppFactory(HttpStatusCode.OK, InstructionRig.HomeStates, routes) { ChangeSettings = changeSettings };
        factory.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(modelTexts));
        return factory;
    }
}
