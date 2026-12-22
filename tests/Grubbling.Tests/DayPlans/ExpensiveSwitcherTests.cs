using System.Net;
using Grubbling.DayPlans;
using Grubbling.Executor;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.DayPlans;

// A high price mode through the app: a fake Home Assistant, the real stores and the real switcher. The planned step is
// 12:00–13:00 local, which is 11:00–12:00 UTC. The switch is off before it.
public sealed class ExpensiveSwitcherTests
{
    const string Mode = "input_boolean.acute_power_mode";
    const string InstructionId = "mode1234";
    const string OnCall = "POST /api/services/input_boolean/turn_on";
    const string OffCall = "POST /api/services/input_boolean/turn_off";

    [Fact]
    public async Task APlannedStep_TurnsTheSwitchOn()
    {
        await using var rig = await RigAsync();

        await RunAsync(rig, PlannerRig.Utc(6, 11));

        Assert.Equal([OnCall], ServiceCalls(rig));
        Assert.True(Assert.Single(await rig.Get<SwitchStore>().ListAsync()).IsOn);
        Assert.Single(await LogAsync(rig, "Price peak, 7.10 kr/kWh at 12"));
    }

    [Fact]
    public async Task TheSwitch_IsTurnedOff_WhenItsStepIsOver()
    {
        await using var rig = await RigAsync();
        await RunAsync(rig, PlannerRig.Utc(6, 11));

        await RunAsync(rig, PlannerRig.Utc(6, 12));

        Assert.Equal([OnCall, OffCall], ServiceCalls(rig));
        Assert.False(Assert.Single(await rig.Get<SwitchStore>().ListAsync()).IsOn);
        Assert.Single(await LogAsync(rig, "The expensive stretch is over."));
    }

    [Fact]
    public async Task APausedInstruction_TurnsTheSwitchOff_AndForgetsIt()
    {
        await using var rig = await RigAsync();
        await RunAsync(rig, PlannerRig.Utc(6, 11));
        var store = rig.Get<InstructionStore>();
        var instruction = (await store.ListAsync()).Single();
        instruction.Status = InstructionStatus.Paused;
        await store.SaveAsync(instruction);

        await RunAsync(rig, PlannerRig.Utc(6, 11, 30));

        Assert.Equal([OnCall, OffCall], ServiceCalls(rig));
        Assert.Empty(await rig.Get<SwitchStore>().ListAsync());
    }

    [Fact]
    public async Task WithNoStepNow_NothingIsCalled()
    {
        await using var rig = await RigAsync();

        await RunAsync(rig, PlannerRig.Utc(6, 10));

        Assert.Empty(ServiceCalls(rig));
    }

    // The switch has no setting, so the setting adjustments leave it alone.
    [Fact]
    public async Task TheSettingAdjustments_LeaveTheSwitchAlone()
    {
        await using var rig = await RigAsync();
        rig.Time.Now = PlannerRig.Utc(6, 11);

        await rig.Get<AdjustmentRunner>().RunAsync(TimeZoneInfo.Utc, null, CancellationToken.None);

        Assert.Empty(ServiceCalls(rig));
    }

    // Dry run is off, because the settings of a test app start with it on, and these tests check the calls that go out.
    static async Task<PlannerRig> RigAsync()
    {
        var rig = new PlannerRig(changeSettings: settings => settings.DryRun = false);
        var mode = """{"entity_id":"input_boolean.acute_power_mode","state":"off","attributes":{"friendly_name":"Akut hög el"}}""";

        rig.Routes["/api/states"] = new FakeRoute(HttpStatusCode.OK, $"[{mode}]");
        rig.Routes["/api/states/input_boolean.acute_power_mode"] = new FakeRoute(HttpStatusCode.OK, mode);

        await rig.Get<InstructionStore>().SaveAsync(new Instruction
        {
            Id = InstructionId,
            Text = "Turn on acute power mode when electricity is over 6 kr, and during sharp price peaks",
            Summary = "High price mode",
            Status = InstructionStatus.Active,
            Adjustment = new Adjustment
            {
                EntityId = Mode,
                OnWhenExpensive = true,
                Intent = "Always over 6 kr/kWh, and during short, sharp price peaks."
            }
        });

        await rig.Get<DayPlanStore>().SaveAsync(Plan());
        return rig;
    }

    static DayPlan Plan()
    {
        var step = new DayPlanStep(InstructionId, Mode, PlannerRig.Utc(6, 11), PlannerRig.Utc(6, 12), 0m, "Price peak, 7.10 kr/kWh at 12", TurnsOn: true);
        return new DayPlan(
            Day: new DateOnly(2026, 11, 6),
            MadeAtUtc: PlannerRig.NowUtc,
            Trigger: "First plan",
            Outlook: "A sharp peak at noon.",
            Steps: [step],
            Struck: [],
            Watch: [],
            FromAi: true,
            ModelName: "Test AI · test-model",
            PriceFingerprint: "prices",
            AdjustmentsKey: "mode1234:1");
    }

    static async Task RunAsync(PlannerRig rig, DateTimeOffset nowUtc)
    {
        rig.Time.Now = nowUtc;
        await rig.Get<ExpensiveSwitcher>().RunAsync(CancellationToken.None);
    }

    static async Task<List<LogEntry>> LogAsync(PlannerRig rig, string message)
    {
        var entries = await rig.Get<ActionLog>().ListAsync(100);
        return entries.Where(entry => entry.Kind == LogKinds.Ran && entry.Message == message).ToList();
    }

    static List<string> ServiceCalls(PlannerRig rig)
    {
        return rig.App.HomeHandler.Calls
            .Where(call => call.StartsWith("POST /api/services/", StringComparison.Ordinal))
            .ToList();
    }
}
