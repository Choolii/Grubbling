using System.Net;
using Grubbling.DayPlans;
using Grubbling.Executor;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.DayPlans;

// A sauna's heat pump through the app: a fake Home Assistant, the real stores and the real switcher. The planned run is
// 12:00–12:45 local, which is 11:00–11:45 UTC. The heat pump is off before it.
public sealed class RunSwitcherTests
{
    const string HeatPump = "climate.bastu_ac";
    const string Heater = "switch.bastu_element";
    const string InstructionId = "sauna123";
    const string ModeCall = "POST /api/services/climate/set_hvac_mode";
    const string SettingCall = "POST /api/services/climate/set_temperature";
    const string StopCall = ModeCall;

    // A run starts with the mode on its own, then the setting.
    static readonly string[] StartCalls = [ModeCall, SettingCall];

    [Fact]
    public async Task APlannedRun_SwitchesTheHeatOn_AtTheStepsSetting()
    {
        await using var rig = await RigAsync(withPlan: true);

        await RunAsync(rig, PlannerRig.Utc(6, 11));

        Assert.Equal(StartCalls, ServiceCalls(rig));
        Assert.Contains("\"hvac_mode\":\"heat\"", ServiceBodies(rig)[0]);
        Assert.Contains("\"temperature\":20", ServiceBodies(rig)[1]);
        var record = Assert.Single(await rig.Get<RunStore>().ListAsync());
        Assert.True(record.IsOn);
        Assert.Single(await LogAsync(rig, "Cheapest hour of the day"));
    }

    [Fact]
    public async Task TheRun_IsSwitchedOff_WhenItsStepIsOver()
    {
        await using var rig = await RigAsync(withPlan: true);
        await RunAsync(rig, PlannerRig.Utc(6, 11));

        await RunAsync(rig, PlannerRig.Utc(6, 11, 45));

        Assert.Equal([.. StartCalls, StopCall], ServiceCalls(rig));
        Assert.Contains("\"hvac_mode\":\"off\"", LastServiceBody(rig));
        Assert.False(Assert.Single(await rig.Get<RunStore>().ListAsync()).IsOn);
        Assert.Single(await LogAsync(rig, "The planned run is over."));
    }

    [Fact]
    public async Task UnderTheFloor_WithNoRunPlanned_ASafetyRunHeats_UntilItsLimit()
    {
        await using var rig = await RigAsync(withPlan: false, cabin: "15.2");

        await RunAsync(rig, PlannerRig.Utc(6, 11));
        await RunAsync(rig, PlannerRig.Utc(6, 11, 30));
        await RunAsync(rig, PlannerRig.Utc(6, 11, 45));

        Assert.Equal([.. StartCalls, StopCall], ServiceCalls(rig));
        Assert.Single(await LogAsync(rig, "Bastu is 15.2 °C, under 16 °C. No run is planned, so Grubbling runs it for 45 minutes."));
        Assert.Single(await LogAsync(rig, "It has run for 45 minutes, the longest run allowed."));
    }

    // The day plan is told when code had to step in, so it can plan those runs itself. A planned run is not counted.
    [Fact]
    public async Task ASafetyRun_IsRemembered_ForADay()
    {
        await using var rig = await RigAsync(withPlan: false, cabin: "15.2");

        await RunAsync(rig, PlannerRig.Utc(6, 11));
        await RunAsync(rig, PlannerRig.Utc(6, 11, 45));
        await RunAsync(rig, PlannerRig.Utc(6, 12, 30));

        var record = Assert.Single(await rig.Get<RunStore>().ListAsync());
        Assert.Equal([PlannerRig.Utc(6, 11), PlannerRig.Utc(6, 12, 30)], record.OwnStartsUtc);
    }

    [Fact]
    public async Task APlannedRun_IsNotRememberedAsOneCodeStarted()
    {
        await using var rig = await RigAsync(withPlan: true);

        await RunAsync(rig, PlannerRig.Utc(6, 11));

        Assert.Empty(Assert.Single(await rig.Get<RunStore>().ListAsync()).OwnStartsUtc);
    }

    [Fact]
    public async Task WarmEnough_WithNoRunPlanned_NothingIsCalled()
    {
        await using var rig = await RigAsync(withPlan: false);

        await RunAsync(rig, PlannerRig.Utc(6, 11));

        Assert.Empty(ServiceCalls(rig));
    }

    // The cabin's sensor is the thermostat: a run ends when the cabin is warm enough, even inside its step.
    [Fact]
    public async Task ARun_IsSwitchedOff_WhenTheCabinIsOverTheCeiling()
    {
        await using var rig = await RigAsync(withPlan: true, stepEnd: PlannerRig.Utc(6, 13));
        await RunAsync(rig, PlannerRig.Utc(6, 11));
        SetCabin(rig, "22.6");

        await RunAsync(rig, PlannerRig.Utc(6, 11, 10));

        Assert.Equal([.. StartCalls, StopCall], ServiceCalls(rig));
        Assert.Single(await LogAsync(rig, "Bastu is 22.6 °C, over 22 °C. It is warm enough, so the run is ended."));
    }

    // Someone else switched the heat pump on, and the cabin is warm. With no working thermostat it would heat on, so it is
    // switched off, and the rest starts from then.
    [Fact]
    public async Task AHeatPumpOnOutsideARun_IsSwitchedOff_WhenTheCabinIsOverTheCeiling()
    {
        await using var rig = await RigAsync(withPlan: false, cabin: "23.6", heatPumpState: "heat");

        await RunAsync(rig, PlannerRig.Utc(6, 11));

        Assert.Equal([StopCall], ServiceCalls(rig));
        Assert.Contains("\"hvac_mode\":\"off\"", LastServiceBody(rig));
        Assert.False(Assert.Single(await rig.Get<RunStore>().ListAsync()).IsOn);
        Assert.Single(await LogAsync(rig, "Bastu is 23.6 °C, over 22 °C. It was on outside Grubbling's runs, so Grubbling switches it off."));
    }

    // A plan can never make a run longer than allowed: the switcher ends it at its limit, inside the step.
    [Fact]
    public async Task ARunThatStartedLate_EndsAtItsLimit_NotAtTheStep()
    {
        await using var rig = await RigAsync(withPlan: true, stepEnd: PlannerRig.Utc(6, 13));
        await RunAsync(rig, PlannerRig.Utc(6, 11));

        await RunAsync(rig, PlannerRig.Utc(6, 11, 45));

        Assert.Equal([.. StartCalls, StopCall], ServiceCalls(rig));
        Assert.Single(await LogAsync(rig, "It has run for 45 minutes, the longest run allowed."));
    }

    // The heat pump is switched by the runs, so the setting adjustments leave it alone.
    [Fact]
    public async Task TheSettingAdjustments_LeaveADeviceThatRunsInTurns_Alone()
    {
        await using var rig = await RigAsync(withPlan: true);
        rig.Time.Now = PlannerRig.Utc(6, 11);

        await rig.Get<AdjustmentRunner>().RunAsync(TimeZoneInfo.Utc, null, CancellationToken.None);

        Assert.Empty(ServiceCalls(rig));
    }

    // A heater on a plug runs the same way, but it is only turned on and off: it has no mode and no setting.
    [Fact]
    public async Task AHeaterOnAPlug_IsTurnedOnForTheRun_AndOffAfterIt()
    {
        await using var rig = await RigAsync(withPlan: true, device: Heater);

        await RunAsync(rig, PlannerRig.Utc(6, 11));
        await RunAsync(rig, PlannerRig.Utc(6, 11, 45));

        Assert.Equal(["POST /api/services/switch/turn_on", "POST /api/services/switch/turn_off"], ServiceCalls(rig));
        Assert.False(Assert.Single(await rig.Get<RunStore>().ListAsync()).IsOn);
    }

    static void SetCabin(PlannerRig rig, string cabin)
    {
        var sensor = $$$"""{"entity_id":"sensor.bastu","state":"{{{cabin}}}","attributes":{"friendly_name":"Bastu","device_class":"temperature","unit_of_measurement":"°C"}}""";
        rig.Routes["/api/states/sensor.bastu"] = new FakeRoute(HttpStatusCode.OK, sensor);
    }

    // Dry run is off, because the settings of a test app start with it on, and these tests check the calls that go out.
    static async Task<PlannerRig> RigAsync(
        bool withPlan, string cabin = "17.4", DateTimeOffset? stepEnd = null, string heatPumpState = "off", string device = HeatPump)
    {
        var rig = new PlannerRig(changeSettings: settings => settings.DryRun = false);
        var heatPump = device == HeatPump
            ? $$$"""{"entity_id":"climate.bastu_ac","state":"{{{heatPumpState}}}","attributes":{"friendly_name":"Bastu AC","temperature":18,"current_temperature":17,"min_temp":8,"max_temp":30}}"""
            : """{"entity_id":"switch.bastu_element","state":"off","attributes":{"friendly_name":"Bastu element"}}""";
        var sensor = $$$"""{"entity_id":"sensor.bastu","state":"{{{cabin}}}","attributes":{"friendly_name":"Bastu","device_class":"temperature","unit_of_measurement":"°C"}}""";

        rig.Routes["/api/states"] = new FakeRoute(HttpStatusCode.OK, $"[{heatPump},{sensor}]");
        rig.Routes[$"/api/states/{device}"] = new FakeRoute(HttpStatusCode.OK, heatPump);
        rig.Routes["/api/states/sensor.bastu"] = new FakeRoute(HttpStatusCode.OK, sensor);

        await rig.Get<InstructionStore>().SaveAsync(new Instruction
        {
            Id = InstructionId,
            Text = "Keep the sauna at 16 °C or more, at most 45 minutes of heat at a time",
            Summary = "Sauna kept dry",
            Status = InstructionStatus.Active,
            Adjustment = new Adjustment
            {
                EntityId = device,
                MinValue = 16,
                MaxValue = 22,
                GuardSensorIds = ["sensor.bastu"],
                GuardBelow = 16m,
                GuardAbove = 22m,
                Intent = "Keep the cabin warm enough that no damp forms.",
                Runs = new AdjustmentRuns { OnMode = device == HeatPump ? "heat" : "on", MaxMinutes = 45, CheapMaxMinutes = 120 }
            }
        });

        if (withPlan)
        {
            await rig.Get<DayPlanStore>().SaveAsync(Plan(stepEnd ?? PlannerRig.Utc(6, 11, 45), device));
        }

        return rig;
    }

    static DayPlan Plan(DateTimeOffset stepEnd, string device)
    {
        return new DayPlan(
            Day: new DateOnly(2026, 11, 6),
            MadeAtUtc: PlannerRig.NowUtc,
            Trigger: "First plan",
            Outlook: "Cheap at noon.",
            Steps: [new DayPlanStep(InstructionId, device, PlannerRig.Utc(6, 11), stepEnd, 20m, "Cheapest hour of the day")],
            Struck: [],
            Watch: [],
            FromAi: true,
            ModelName: "Test AI · test-model",
            PriceFingerprint: "prices",
            AdjustmentsKey: "sauna123:1");
    }

    static async Task RunAsync(PlannerRig rig, DateTimeOffset nowUtc)
    {
        rig.Time.Now = nowUtc;
        await rig.Get<RunSwitcher>().RunAsync(CancellationToken.None);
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

    static List<string> ServiceBodies(PlannerRig rig)
    {
        var handler = rig.App.HomeHandler;
        return handler.Calls
            .Zip(handler.Bodies)
            .Where(pair => pair.First.StartsWith("POST /api/services/", StringComparison.Ordinal))
            .Select(pair => pair.Second)
            .ToList();
    }

    static string LastServiceBody(PlannerRig rig)
    {
        return ServiceBodies(rig)[^1];
    }
}
