using System.Net;
using Grubbling.DayPlans;
using Grubbling.Executor;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.DayPlans;

// A quota through the app: a fake Home Assistant with a switch and an energy meter, the real stores and the real switcher.
// The planned step is 12:00–13:00 local, which is 11:00–12:00 UTC. The period is Monday 2 to Monday 9 November, which
// ends at 23:00 UTC on Sunday 8 November.
public sealed class QuotaSwitcherTests
{
    const string Charger = "switch.charger";
    const string Meter = "sensor.charger_energy";
    const string InstructionId = "quota12";
    const string OnCall = "POST /api/services/switch/turn_on";
    const string OffCall = "POST /api/services/switch/turn_off";

    static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");

    [Fact]
    public async Task APlannedStep_TurnsTheSwitchOn()
    {
        await using var rig = await RigAsync();

        await RunAsync(rig, PlannerRig.Utc(6, 11));

        Assert.Equal([OnCall], ServiceCalls(rig));
        Assert.True(Assert.Single(await rig.Get<QuotaStore>().ListAsync()).IsOn);
        Assert.Single(await LogAsync(rig, "Cheap hours, 0.8 kr/kWh"));
    }

    [Fact]
    public async Task TheAmountIsDone_TurnsTheSwitchOff()
    {
        await using var rig = await RigAsync();
        await RunAsync(rig, PlannerRig.Utc(6, 11));

        SetMeter(rig, "111");
        await RunAsync(rig, PlannerRig.Utc(6, 11, 30));

        Assert.Equal([OnCall, OffCall], ServiceCalls(rig));
        Assert.Single(await LogAsync(rig, "The 10 kWh for the period are done."));
    }

    [Fact]
    public async Task TheStepIsOver_TurnsTheSwitchOff()
    {
        await using var rig = await RigAsync();
        await RunAsync(rig, PlannerRig.Utc(6, 11));

        await RunAsync(rig, PlannerRig.Utc(6, 12));

        Assert.Equal([OnCall, OffCall], ServiceCalls(rig));
        Assert.False(Assert.Single(await rig.Get<QuotaStore>().ListAsync()).IsOn);
        Assert.Single(await LogAsync(rig, "The planned hours are over."));
    }

    // No step covers this time, but the period ends in 5 hours with 10 kWh still to do, so the switch runs now.
    [Fact]
    public async Task ThePeriodWouldEndShort_TurnsTheSwitchOnWithoutAStep()
    {
        await using var rig = await RigAsync();
        await rig.Get<DayPlanStore>().SaveAsync(Plan());

        await RunAsync(rig, new DateTimeOffset(2026, 11, 8, 18, 0, 0, TimeSpan.Zero));

        Assert.Equal([OnCall], ServiceCalls(rig));
        Assert.Single(await LogAsync(rig, "10 kWh is still needed before Mon 00:00, so it runs now."));
    }

    [Fact]
    public async Task TheCount_IsSaved_BetweenPasses()
    {
        await using var rig = await RigAsync();
        await RunAsync(rig, PlannerRig.Utc(6, 11));

        SetMeter(rig, "104");
        await RunAsync(rig, PlannerRig.Utc(6, 11, 30));

        var record = Assert.Single(await rig.Get<QuotaStore>().ListAsync());
        Assert.Equal((4m, 104m), (record.Done, record.LastMeter));
    }

    [Fact]
    public async Task APausedInstruction_TurnsTheSwitchOff()
    {
        await using var rig = await RigAsync();
        await RunAsync(rig, PlannerRig.Utc(6, 11));
        var store = rig.Get<InstructionStore>();
        var instruction = (await store.ListAsync()).Single();
        instruction.Status = InstructionStatus.Paused;
        await store.SaveAsync(instruction);

        await RunAsync(rig, PlannerRig.Utc(6, 11, 30));

        Assert.Equal([OnCall, OffCall], ServiceCalls(rig));
        var record = Assert.Single(await rig.Get<QuotaStore>().ListAsync());
        Assert.False(record.IsOn);
    }

    [Fact]
    public async Task WithNoStepNow_NothingIsCalled()
    {
        await using var rig = await RigAsync();

        await RunAsync(rig, PlannerRig.Utc(6, 10));

        Assert.Empty(ServiceCalls(rig));
    }

    // Dry run is off, because the settings of a test app start with it on, and these tests check the calls that go out.
    static async Task<PlannerRig> RigAsync()
    {
        var rig = new PlannerRig(changeSettings: settings => settings.DryRun = false);
        var charger = """{"entity_id":"switch.charger","state":"off","attributes":{"friendly_name":"Laddare"}}""";
        rig.Routes["/api/states/switch.charger"] = new FakeRoute(HttpStatusCode.OK, charger);
        SetMeter(rig, "100");

        await rig.Get<InstructionStore>().SaveAsync(new Instruction
        {
            Id = InstructionId,
            Text = "Charge the car to 10 kWh each week, on the cheapest hours",
            Summary = "Car charging",
            Status = InstructionStatus.Active,
            Adjustment = new Adjustment
            {
                EntityId = Charger,
                Quota = new AdjustmentQuota { Amount = 10, Unit = QuotaUnits.Kwh, EveryDays = 7, MeterSensorId = Meter }
            }
        });

        await rig.Get<DayPlanStore>().SaveAsync(Plan(Step()));
        return rig;
    }

    static void SetMeter(PlannerRig rig, string kwh)
    {
        var meter = """{"entity_id":"sensor.charger_energy","state":"READING","attributes":{"unit_of_measurement":"kWh"}}""".Replace("READING", kwh);
        rig.Routes["/api/states/sensor.charger_energy"] = new FakeRoute(HttpStatusCode.OK, meter);
    }

    static DayPlanStep Step()
    {
        return new DayPlanStep(InstructionId, Charger, PlannerRig.Utc(6, 11), PlannerRig.Utc(6, 12), 0m, "Cheap hours, 0.8 kr/kWh", TurnsOn: true);
    }

    static DayPlan Plan(params DayPlanStep[] steps)
    {
        return new DayPlan(
            Day: new DateOnly(2026, 11, 6),
            MadeAtUtc: PlannerRig.NowUtc,
            Trigger: "First plan",
            Outlook: "Cheap hours at noon.",
            Steps: [.. steps],
            Struck: [],
            Watch: [],
            FromAi: true,
            ModelName: "Test AI · test-model",
            PriceFingerprint: "prices",
            AdjustmentsKey: "quota12:1");
    }

    static async Task RunAsync(PlannerRig rig, DateTimeOffset nowUtc)
    {
        rig.Time.Now = nowUtc;
        await rig.Get<QuotaSwitcher>().RunAsync(Zone, CancellationToken.None);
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
