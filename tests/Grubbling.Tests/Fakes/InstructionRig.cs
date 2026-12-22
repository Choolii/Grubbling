using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Grubbling.Automations;
using Grubbling.Executor;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;
using Grubbling.Llm;
using Grubbling.Planner;
using Grubbling.Reviews;
using Grubbling.Rules;
using Grubbling.Settings;

namespace Grubbling.Tests.Fakes;

// The real drafting code, wired to a fake Home Assistant and a fake LLM. Tests change the fake home through
// States, and read what was sent to the model through SentMessages.
public sealed class InstructionRig
{
    // 10:00 UTC in November is 11:00 in Stockholm, which is a Friday.
    public static readonly DateTimeOffset NowUtc = new(2026, 11, 6, 10, 0, 0, TimeSpan.Zero);

    public const string HomeStates = """
        [
          { "entity_id": "switch.floor_heat", "state": "off", "attributes": { "friendly_name": "Floor heating" } },
          { "entity_id": "switch.water_heater", "state": "off", "attributes": { "friendly_name": "Water heater" } },
          { "entity_id": "lock.garage", "state": "locked", "attributes": { "friendly_name": "Garage lock" } }
        ]
        """;

    public const string HomeStatesWithoutFloorHeat = """
        [
          { "entity_id": "switch.water_heater", "state": "off", "attributes": { "friendly_name": "Water heater" } },
          { "entity_id": "lock.garage", "state": "locked", "attributes": { "friendly_name": "Garage lock" } }
        ]
        """;

    public InstructionRig(TempDirectory folder, params string[] modelTexts)
    {
        Settings = TestSettings.For(folder.Folder);

        States = new FakeRoute(HttpStatusCode.OK, HomeStates);
        var homeAssistant = CreateHomeAssistant();

        var llmRoutes = new Dictionary<string, FakeRoute>
        {
            [FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(modelTexts))
        };
        LlmHandler = new FakeHttpHandler(HttpStatusCode.OK, "{}", llmRoutes);
        var llm = new LlmClient(new HttpClient(LlmHandler), new AiUsageStore(Settings, TimeProvider.System));

        // One provider, pointed at the fake LLM, with one model that drafts. The store is async, and the rig is built in
        // a constructor, so it waits here.
        Providers = new ProviderStore(Settings);
        var provider = Providers.AddAsync(new ProviderForm("Test AI", "http://llm.test/v1", "llm-test-key", null))
            .GetAwaiter()
            .GetResult();
        Model = Providers.AddModelAsync(provider.Id, new ModelForm("test-model", null, null, null))
            .GetAwaiter()
            .GetResult();
        DraftModel = Providers.ResolveAsync(Model.Id)
            .GetAwaiter()
            .GetResult()!;

        var homeStore = new HomeStore(Settings);
        Overview = new HomeOverview(homeAssistant, homeStore, NullLogger<HomeOverview>.Instance);
        var clock = new HomeClock(homeAssistant, new FixedTimeProvider(NowUtc), new ZoneMemory(), NullLogger<HomeClock>.Instance);

        Store = new InstructionStore(Settings);
        Drafter = new InstructionDrafter(llm, clock, new ReviewHistory(new DayReviewStore(Settings)));
        var log = new ActionLog(Settings, NullLogger<ActionLog>.Instance);
        var lookup = new DeviceLookup(new StateCache(), homeAssistant, homeStore);
        var stopped = new StoppedGoals(lookup, log, new FixedTimeProvider(NowUtc), NullLogger<StoppedGoals>.Instance);
        var time = new FixedTimeProvider(NowUtc);
        Gate = new AutomationGate();
        Ledger = new AutomationLedger(Settings);
        Automations = new AutomationSync(
            homeAssistant,
            Store,
            Ledger,
            Gate,
            log,
            Settings,
            time,
            NullLogger<AutomationSync>.Instance);

        Service = new InstructionService(
            Store,
            Providers,
            Drafter,
            Overview,
            homeStore,
            new PlanQueue(Settings),
            stopped,
            Automations,
            Gate,
            NullLogger<InstructionService>.Instance,
            Settings);
    }

    public AutomationSync Automations { get; }

    public AutomationLedger Ledger { get; }

    public AutomationGate Gate { get; }

    // The fake Home Assistant behind the automation calls. Tests read the calls it was sent.
    public FakeHttpHandler HomeHandler { get; private set; } = null!;

    // Answers every automation call. A test changes it, such as to refuse writes or to fail a delete.
    public FakeRoute AutomationRoute { get; } = new(HttpStatusCode.OK, "{\"result\":\"ok\"}");

    // The home's states as typed objects, for tests that load the state cache the way the app does at startup.
    public static List<EntityState> HomeStateList()
    {
        return JsonSerializer.Deserialize<List<EntityState>>(HomeStates) ?? [];
    }

    public GrubblingSettings Settings { get; }

    // The states the fake Home Assistant returns. Replace it to remove a device between two calls.
    public FakeRoute States { get; }

    public FakeHttpHandler LlmHandler { get; }

    public InstructionStore Store { get; }

    public ProviderStore Providers { get; }

    // The model the rig set up. It is the drafting model, and DraftedBy names it.
    public AiModel Model { get; }

    // The same model with its provider's connection, which is what the drafter takes.
    public ResolvedModel DraftModel { get; }

    public InstructionDrafter Drafter { get; }

    public InstructionService Service { get; }

    public HomeOverview Overview { get; }

    // The messages in the last request to the model, as role and content pairs.
    public List<(string Role, string Content)> SentMessages()
    {
        using var body = JsonDocument.Parse(LlmHandler.Body);

        return body.RootElement.GetProperty("messages")
            .EnumerateArray()
            .Select(message => (message.GetProperty("role").GetString()!, message.GetProperty("content").GetString()!))
            .ToList();
    }

    HomeAssistantClient CreateHomeAssistant()
    {
        var routes = new Dictionary<string, FakeRoute>
        {
            ["/api/states"] = States,
            ["/api/template"] = new FakeRoute(HttpStatusCode.OK, "[\"switch.floor_heat\",\"Bathroom\"]"),
            ["/api/config"] = new FakeRoute(HttpStatusCode.OK, "{\"time_zone\":\"Europe/Stockholm\"}"),
            ["/api/config/automation/config/*"] = AutomationRoute
        };

        HomeHandler = new FakeHttpHandler(HttpStatusCode.OK, "[]", routes);
        return new HomeAssistantClient(new HttpClient(HomeHandler), Settings);
    }
}
