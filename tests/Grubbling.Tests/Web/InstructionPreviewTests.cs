using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Grubbling.Checks;
using Grubbling.Executor;
using Grubbling.HomeAssistant;
using Grubbling.Planner;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Web;

public sealed class InstructionPreviewTests
{
    [Fact]
    public async Task RulePreview_ReportsConditionsAndLeavesAnotherRuleLive()
    {
        var automations = new FakeAutomationStore();
        await using var factory = CreateFactory(automations, dryRun: false);
        using var client = factory.CreateClient();
        var live = await SaveRuleAsync(factory, "switch.water_heater");
        var preview = await SaveRuleAsync(factory, "switch.floor_heat");

        await PostAsync(client, live, "activate");
        Assert.True((await PostAsync(client, preview, "preview")).GetProperty("previewOnly").GetBoolean());
        Assert.Equal("switch.turn_on", Automation(automations, live)["actions"]![0]!["action"]!.GetValue<string>());
        var config = Automation(automations, preview);
        Assert.Empty(config["conditions"]!.AsArray());
        var step = config["actions"]![0]!;
        Assert.Equal("lock.garage", step["if"]![0]!["entity_id"]!.GetValue<string>());
        Assert.DoesNotContain("switch.turn_on", config.ToJsonString());

        var executor = factory.Services.GetRequiredService<ExecutorService>();
        await executor.HandleFiringAsync(new AutomationFired(preview.AutomationId, "automation.preview", "trigger", "Grubbling preview: Rule"));
        await executor.HandleFiringAsync(PreviewEvent(step["else"]![0]!, "blocked"));
        await executor.HandleFiringAsync(PreviewEvent(step["then"]![0]!, "passed"));

        var runs = await client.GetFromJsonAsync<List<RuleRun>>($"/api/rule-runs?instructionId={preview.Id}");
        Assert.Equal(2, runs!.Count);
        var blocked = Assert.Single(runs, run => run.BlockedBy is not null);
        Assert.Equal("lock.garage must be locked", blocked.BlockedBy);
        Assert.Empty(blocked.Actions);
        var passed = Assert.Single(runs, run => run.BlockedBy is null);
        Assert.True(passed.DryRun);
        Assert.Equal("switch.turn_on", Assert.Single(passed.Actions).Service);

        Assert.False((await PostAsync(client, preview, "go-live")).GetProperty("previewOnly").GetBoolean());
        config = Automation(automations, preview);
        Assert.Single(config["conditions"]!.AsArray());
        Assert.Equal("switch.turn_on", config["actions"]![0]!["action"]!.GetValue<string>());
    }

    [Fact]
    public async Task GoalPreview_StaysDryRunEvenWhenADueActionSurvivesPromotion()
    {
        await using var factory = CreateFactory(new FakeAutomationStore(), dryRun: false);
        using var client = factory.CreateClient();
        using var scope = factory.Services.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<InstructionStore>();
        var goal = new Instruction
        {
            Text = "Heat water by 06:30",
            Status = InstructionStatus.Ready,
            Goal = RuleFixtures.GoalFor("switch.water_heater")
        };
        await store.SaveAsync(goal);
        await PostAsync(client, goal, "preview");

        var planner = scope.ServiceProvider.GetRequiredService<GoalPlanner>();
        var plan = await planner.PlanAsync((await store.GetAsync(goal.Id))!, prices: null);
        Assert.NotEmpty(plan!.Actions);
        Assert.All(plan.Actions, action => Assert.True(action.PreviewOnly));
        var on = plan.Actions.First(action => action.Service == "switch.turn_on");
        var runner = scope.ServiceProvider.GetRequiredService<PlannedActionRunner>();
        await runner.RunDueAsync([on], on.AtUtc, default);
        Assert.DoesNotContain("POST /api/services/switch/turn_on", factory.HomeHandler.Calls);

        await PostAsync(client, goal, "go-live");
        Assert.Empty(await scope.ServiceProvider.GetRequiredService<PlanQueue>().ListAsync());
        await runner.RunDueAsync([on], on.AtUtc, default);
        Assert.DoesNotContain("POST /api/services/switch/turn_on", factory.HomeHandler.Calls);

        var live = await planner.PlanAsync((await store.GetAsync(goal.Id))!, prices: null);
        var liveOn = live!.Actions.First(action => action.Service == "switch.turn_on");
        await runner.RunDueAsync([liveOn], liveOn.AtUtc, default);
        Assert.Contains("POST /api/services/switch/turn_on", factory.HomeHandler.Calls);
    }

    [Fact]
    public async Task PreviewSurvivesPauseAndActivate_AndGlobalDryRunBlocksGoingLive()
    {
        var automations = new FakeAutomationStore();
        await using var factory = CreateFactory(automations, dryRun: true);
        using var client = factory.CreateClient();
        var rule = await SaveRuleAsync(factory, "switch.floor_heat");

        await PostAsync(client, rule, "preview");
        await PostAsync(client, rule, "pause");
        Assert.True((await PostAsync(client, rule, "activate")).GetProperty("previewOnly").GetBoolean());
        using var blocked = await client.PostAsync($"/api/instructions/{rule.Id}/go-live", null);

        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.DoesNotContain("switch.turn_on", Automation(automations, rule).ToJsonString());
    }

    static GrubblingAppFactory CreateFactory(FakeAutomationStore automations, bool dryRun)
    {
        return new GrubblingAppFactory(HttpStatusCode.OK, InstructionRig.HomeStates)
        {
            ChangeSettings = settings => settings.DryRun = dryRun,
            HomeAnswer = request => request.Path switch
            {
                var path when path.StartsWith("/api/config/automation/config/", StringComparison.Ordinal) => automations.Answer(request),
                "/api/states" => (HttpStatusCode.OK, InstructionRig.HomeStates),
                "/api/states/switch.water_heater" => (HttpStatusCode.OK, """{"entity_id":"switch.water_heater","state":"off","attributes":{"friendly_name":"Water heater"}}"""),
                "/api/config" => (HttpStatusCode.OK, """{"time_zone":"Europe/Stockholm"}"""),
                _ => (HttpStatusCode.OK, "[]")
            }
        };
    }

    static async Task<Instruction> SaveRuleAsync(GrubblingAppFactory factory, string entityId)
    {
        var rule = RuleFixtures.ActionRule("switch.turn_on", entityId);
        rule.Conditions = [new RuleCondition { Type = RuleTypes.State, EntityId = "lock.garage", Is = "locked" }];
        var instruction = new Instruction { Text = $"Turn on {entityId}", Status = InstructionStatus.Ready, Rule = rule };
        await factory.Services.GetRequiredService<InstructionStore>().SaveAsync(instruction);
        return instruction;
    }

    static JsonObject Automation(FakeAutomationStore automations, Instruction instruction)
    {
        return JsonNode.Parse(automations.Saved[instruction.AutomationId])!.AsObject();
    }

    static AutomationFired PreviewEvent(JsonNode action, string contextId)
    {
        var json = JsonSerializer.Serialize(new
        {
            type = "event",
            @event = new { event_type = action["event"], data = action["event_data"], context = new { id = contextId } }
        });
        return HomeAssistantEvents.TryParseAutomationFired(json)!;
    }

    static async Task<JsonElement> PostAsync(HttpClient client, Instruction instruction, string action)
    {
        using var response = await client.PostAsync($"/api/instructions/{instruction.Id}/{action}", null);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }
}
