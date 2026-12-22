using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Grubbling.Agents;
using Grubbling.Automations;
using Grubbling.Checks;
using Grubbling.Executor;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;
using Grubbling.Rules;
using Grubbling.Settings;

namespace Grubbling.Tests.Fakes;

// The automation sync, the run watcher and the missed-run check, wired to a fake Home Assistant that keeps automations
// (FakeAutomationStore) and to real stores in one temp folder. The clock is moved by hand, so a test chooses when things happen.
public sealed class AutomationRig
{
    // 2026-11-06 is a Friday. 05:30 UTC is 06:30 in Stockholm, when the rules of these tests are due.
    public static readonly DateTimeOffset StartUtc = new(2026, 11, 6, 5, 30, 0, TimeSpan.Zero);

    const string AutomationPath = "/api/config/automation/config/";

    public AutomationRig(TempDirectory folder, bool dryRun = false)
    {
        Settings = TestSettings.For(folder.Folder);
        Settings.DryRun = dryRun;

        Time = new ManualTimeProvider(StartUtc);
        Automations = new FakeAutomationStore();
        Handler = new FakeHttpHandler(HttpStatusCode.OK, "{}")
        {
            Answer = AnswerHomeAssistant
        };

        var homeAssistant = new HomeAssistantClient(new HttpClient(Handler), Settings);
        Store = new InstructionStore(Settings);
        Ledger = new AutomationLedger(Settings);
        Gate = new AutomationGate();
        Log = new ActionLog(Settings, NullLogger<ActionLog>.Instance);
        Runs = new RuleRunStore(Settings);
        Pending = new PendingRuleChecks();
        Socket = new SocketHealth();
        Events = new AgentEvents();
        Cache = new StateCache();
        Cache.Load(InstructionRig.HomeStateList());
        Plan = new PlanQueue(Settings);
        Guard = new LoopGuard(Store, Log, Plan);

        var clock = new HomeClock(homeAssistant, Time, new ZoneMemory(), NullLogger<HomeClock>.Instance);
        Sync = new AutomationSync(homeAssistant, Store, Ledger, Gate, Log, Settings, Time, NullLogger<AutomationSync>.Instance);
        Watcher = new RuleRunWatcher(Store, Runs, Pending, Cache, Guard, Sync, Gate, Log, Settings, Time);
        Missed = new RuleMissedChecker(Store, Runs, Log, clock, Socket, Settings, Events, Time);
    }

    public GrubblingSettings Settings { get; }

    public AgentEvents Events { get; }

    public ManualTimeProvider Time { get; }

    public FakeAutomationStore Automations { get; }

    public FakeHttpHandler Handler { get; }

    public InstructionStore Store { get; }

    public AutomationLedger Ledger { get; }

    public AutomationGate Gate { get; }

    public ActionLog Log { get; }

    public RuleRunStore Runs { get; }

    public PendingRuleChecks Pending { get; }

    public SocketHealth Socket { get; }

    public StateCache Cache { get; }

    public PlanQueue Plan { get; }

    public LoopGuard Guard { get; }

    public AutomationSync Sync { get; }

    public RuleRunWatcher Watcher { get; }

    public RuleMissedChecker Missed { get; }

    // When set, Home Assistant refuses every saved automation, as it does for a config it cannot validate.
    public bool RefuseWrites { get; set; }

    // Saves a rule and returns it, switched on one hour before the test's clock. Nothing is written to Home Assistant:
    // a test that needs the automation writes it with Sync.TryWriteAsync.
    public async Task<Instruction> SaveActiveRuleAsync(Rule? rule = null, string status = InstructionStatus.Active)
    {
        var instruction = new Instruction
        {
            Text = "Floor heat on at 06:30",
            Summary = "Floor heat on at 06:30",
            Status = status,
            Rule = rule ?? RuleFixtures.ActionRule("switch.turn_on", "switch.floor_heat"),
            ActivatedUtc = StartUtc.AddHours(-1)
        };

        await Store.SaveAsync(instruction);
        return instruction;
    }

    // What the fake Home Assistant answers. The automation paths go to the store, and anything else gets the time zone.
    (HttpStatusCode Status, string Body) AnswerHomeAssistant(FakeHttpHandler handler)
    {
        if (handler.Path.StartsWith(AutomationPath, StringComparison.Ordinal))
        {
            if (RefuseWrites && handler.Method == "POST")
            {
                return (HttpStatusCode.BadRequest, "{\"message\":\"Message malformed: invalid trigger\"}");
            }

            return Automations.Answer(handler);
        }

        return (HttpStatusCode.OK, "{\"time_zone\":\"Europe/Stockholm\"}");
    }
}
