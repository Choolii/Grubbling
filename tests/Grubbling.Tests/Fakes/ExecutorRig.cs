using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Grubbling.Agents;
using Grubbling.Executor;
using Grubbling.Expectations;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;
using Grubbling.Rules;
using Grubbling.Settings;

namespace Grubbling.Tests.Fakes;

// The executor wired to a fake Home Assistant and real stores in one temp folder. The same clock as InstructionRig.
// The state cache starts with the home's states, as the app has them after a reload.
// Tests read what happened from Handler.Calls, the action log and the overrides.
public sealed class ExecutorRig
{
    public ExecutorRig(TempDirectory folder, bool dryRun = false)
    {
        Settings = TestSettings.For(folder.Folder);
        Settings.DryRun = dryRun;

        Routes = new Dictionary<string, FakeRoute>
        {
            ["/api/states"] = new FakeRoute(HttpStatusCode.OK, InstructionRig.HomeStates),
            ["/api/template"] = new FakeRoute(HttpStatusCode.OK, "[\"switch.floor_heat\",\"Bathroom\"]"),
            ["/api/config"] = new FakeRoute(HttpStatusCode.OK, "{\"time_zone\":\"Europe/Stockholm\"}"),

            // Home Assistant answers 404 for an entity that does not exist.
            ["/api/states/switch.nope"] = new FakeRoute(HttpStatusCode.NotFound, "{\"message\":\"Entity not found.\"}")
        };

        // Service paths that have no route answer 200 with an empty list, so a plain call succeeds.
        Handler = new FakeHttpHandler(HttpStatusCode.OK, "[]", Routes);
        var homeAssistant = new HomeAssistantClient(new HttpClient(Handler), Settings);
        var time = new FixedTimeProvider(InstructionRig.NowUtc);

        Cache = new StateCache();
        Cache.Load(InstructionRig.HomeStateList());

        Store = new InstructionStore(Settings);
        Overrides = new OverrideTracker(Settings, time);
        Log = new ActionLog(Settings, NullLogger<ActionLog>.Instance);
        RetryTime = new ManualTimeProvider(InstructionRig.NowUtc);
        Retry = new ServiceRetry(RetryTime, NullLogger<ServiceRetry>.Instance);

        Homes = new HomeStore(Settings);
        var lookup = new DeviceLookup(Cache, homeAssistant, Homes);
        Clock = new HomeClock(homeAssistant, time, new ZoneMemory(), NullLogger<HomeClock>.Instance);
        Agents = new AgentStore(Settings);
        StateChecks = new PendingStateChecks();
        Runner = new ServiceRunner(Store, lookup, homeAssistant, Clock, Overrides, Log, Retry, Settings, new AgentCalls(Agents), StateChecks, time);
        Events = new AgentEvents();
        FollowThrough = new StateFollowThrough(StateChecks, Cache, Overrides, Runner, Log, Events);

        Plan = new PlanQueue(Settings);
    }

    public GrubblingSettings Settings { get; }

    public Dictionary<string, FakeRoute> Routes { get; }

    public FakeHttpHandler Handler { get; }

    public InstructionStore Store { get; }

    // The saved device profiles, so a test can protect a device the way the UI does.
    public HomeStore Homes { get; }

    public OverrideTracker Overrides { get; }

    public ActionLog Log { get; }

    public ServiceRetry Retry { get; }

    public ServiceRunner Runner { get; }

    // The agents the runner reads for an agent's call. A test adds an agent here to make its calls.
    public AgentStore Agents { get; }

    public HomeClock Clock { get; }

    public StateCache Cache { get; }

    public PlanQueue Plan { get; }

    // The calls waiting for their state check, and the check itself (see StateFollowThrough).
    public PendingStateChecks StateChecks { get; }

    public StateFollowThrough FollowThrough { get; }

    // What the follow-through published for the agents.
    public AgentEvents Events { get; }

    // The clock the retry helper waits on. Its timers fire at once.
    public ManualTimeProvider RetryTime { get; }

    // The waits the retry helper asked for, in order. The tests do not really wait.
    public List<TimeSpan> Waits => RetryTime.Delays;

    // Saves an instruction with one action on the floor heat, and returns its id.
    public async Task<string> SaveInstructionAsync(string status = InstructionStatus.Active)
    {
        return await SaveRuleAsync(RuleFixtures.ActionRule("switch.turn_on", "switch.floor_heat"), status);
    }

    // Saves an instruction with the given rule, and returns its id. The summary is what the log's reason shows.
    public async Task<string> SaveRuleAsync(Rule rule, string status = InstructionStatus.Active, string summary = "Floor heat on at 06:30")
    {
        var instruction = new Instruction
        {
            Text = summary,
            Summary = summary,
            Status = status,
            Rule = rule
        };

        await Store.SaveAsync(instruction);
        return instruction.Id;
    }

    public static ActionRequest Request(
        string instructionId,
        string service = "switch.turn_on",
        string? entityId = "switch.floor_heat",
        Dictionary<string, JsonElement>? data = null)
    {
        return new ActionRequest
        {
            InstructionId = instructionId,
            Service = service,
            EntityId = entityId,
            Data = data,
            Reason = "Floor heat before the shower"
        };
    }

    // Every service call sent to Home Assistant, in order, as "POST /api/services/domain/service".
    public List<string> ServiceCalls()
    {
        return Handler.Calls
            .Where(call => call.StartsWith("POST /api/services/", StringComparison.Ordinal))
            .ToList();
    }
}
