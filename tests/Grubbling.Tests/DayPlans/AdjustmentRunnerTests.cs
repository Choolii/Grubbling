using System.Net;
using System.Text.Json;
using Grubbling.Agents;
using Grubbling.Checks;
using Grubbling.DayPlans;
using Grubbling.Executor;
using Grubbling.HomeAssistant;
using Grubbling.Llm;
using Grubbling.Planner;
using Grubbling.Rules;
using Grubbling.Settings;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.DayPlans;

// The adjustments through the app: a fake Home Assistant, the real stores and the real runner. The planned step is
// 12:00–13:00 local, which is 11:00–12:00 UTC, and the heat pump is at 20 °C before it.
public sealed class AdjustmentRunnerTests
{
    const string HeatPump = "climate.heat_pump";
    const string InstructionId = "abc12345";
    const string SetRoute = "/api/services/climate/set_temperature";
    const string SetCall = "POST " + SetRoute;
    const string HeatPumpRoute = "/api/states/climate.heat_pump";
    const string GuardRoute = "/api/states/sensor.vardagsrum";

    static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");

    const string HeatPumpJson = """
        {"entity_id":"climate.heat_pump","state":"heat","attributes":{"friendly_name":"Heat pump","temperature":20,"current_temperature":20.4}}
        """;

    const string HomeStates = """
        [
          {"entity_id":"climate.heat_pump","state":"heat","attributes":{"friendly_name":"Heat pump","temperature":20,"current_temperature":20.4,"min_temp":5,"max_temp":30}},
          {"entity_id":"sensor.vardagsrum","state":"20.8","attributes":{"friendly_name":"Living room","device_class":"temperature","unit_of_measurement":"°C"}}
        ]
        """;

    [Fact]
    public async Task AStep_IsSet_WithTheClimateServiceAndTheTemperature()
    {
        await using var rig = await RigAsync();

        await RunAsync(rig, PlannerRig.Utc(6, 11));

        Assert.Equal([SetCall], ServiceCalls(rig));
        Assert.Contains("\"temperature\":18", LastServiceBody(rig));
        Assert.Contains("\"entity_id\":\"climate.heat_pump\"", LastServiceBody(rig));
        var entry = Assert.Single(await LogAsync(rig, LogKinds.Ran));
        Assert.Equal("Most expensive stretch of the day", entry.Message);
        Assert.Equal(InstructionId, entry.InstructionId);
        Assert.Contains(new LogDetail("Temperature", "18 °C"), entry.Details!);
    }

    [Fact]
    public async Task TheReturnValue_IsReadBeforeTheChange()
    {
        await using var rig = await RigAsync();

        await RunAsync(rig, PlannerRig.Utc(6, 11));

        var record = Assert.Single(await StateAsync(rig));
        Assert.Equal(18m, record.AppliedValue);
        Assert.Equal(20m, record.ReturnValue);
    }

    [Fact]
    public async Task TheDevice_IsPutBack_WhenTheStepIsOver()
    {
        await using var rig = await RigAsync();
        await RunAsync(rig, PlannerRig.Utc(6, 11));

        await RunAsync(rig, PlannerRig.Utc(6, 12));

        Assert.Equal([SetCall, SetCall], ServiceCalls(rig));
        Assert.Contains("\"temperature\":20", LastServiceBody(rig));
        Assert.Empty(await StateAsync(rig));
        var restore =Assert.Single(await RanWithMessageAsync(rig, "Back to 20 °C: the planned change is over."));
        Assert.Equal(InstructionId, restore.InstructionId);
    }

    [Fact]
    public async Task TheDevice_IsPutBack_AfterTheInstructionIsPaused()
    {
        await using var rig = await RigAsync();
        await RunAsync(rig, PlannerRig.Utc(6, 11));
        await PauseAsync(rig);

        await RunAsync(rig, PlannerRig.Utc(6, 11, 30));

        Assert.Equal([SetCall, SetCall], ServiceCalls(rig));
        Assert.Contains("\"temperature\":20", LastServiceBody(rig));
        Assert.Empty(await StateAsync(rig));
    }

    [Fact]
    public async Task TheDevice_IsNotPutBack_AfterAManualChange()
    {
        await using var rig = await RigAsync();
        await RunAsync(rig, PlannerRig.Utc(6, 11));
        await rig.Get<OverrideTracker>().StartOverrideAsync(HeatPump, PlannerRig.Utc(6, 14));

        await RunAsync(rig, PlannerRig.Utc(6, 12));

        Assert.Single(ServiceCalls(rig));
        Assert.Empty(await StateAsync(rig));
        var entry = Assert.Single(await LogAsync(rig, LogKinds.Override));
        Assert.Equal("You changed it by hand, so Grubbling leaves it as you set it.", entry.Message);
    }

    [Fact]
    public async Task ADryRun_LogsTheChange_AndTheWouldBePutBack_AndCallsNothing()
    {
        await using var rig = await RigAsync(dryRun: true);

        await RunAsync(rig, PlannerRig.Utc(6, 11));
        await RunAsync(rig, PlannerRig.Utc(6, 12));

        Assert.Empty(ServiceCalls(rig));
        var entries = await LogAsync(rig, LogKinds.DryRun);
        Assert.Equal(
            ["Would call climate.set_temperature on climate.heat_pump: Back to 20 °C: the planned change is over.",
             "Would call climate.set_temperature on climate.heat_pump: Most expensive stretch of the day"],
            entries.Select(entry => entry.Message));
        Assert.Empty(await StateAsync(rig));
    }

    [Fact]
    public async Task AFailedCall_IsTriedAgainAfterFifteenMinutes_AndNotBefore()
    {
        await using var rig = await RigAsync();
        rig.Routes[SetRoute] = new FakeRoute(HttpStatusCode.InternalServerError, "busy");

        await RunAsync(rig, PlannerRig.Utc(6, 11));
        Assert.Equal(3, ServiceCalls(rig).Count);

        await RunAsync(rig, PlannerRig.Utc(6, 11, 1));
        await RunAsync(rig, PlannerRig.Utc(6, 11, 14));
        Assert.Equal(3, ServiceCalls(rig).Count);

        await RunAsync(rig, PlannerRig.Utc(6, 11, 15));
        Assert.Equal(6, ServiceCalls(rig).Count);
    }

    // A call that timed out may still have reached the pump. The retry then reads 18 from it, which is not the normal setting.
    [Fact]
    public async Task AFailedCall_KeepsTheReturnValue_SoTheRetryDoesNotTakeThePlannedValueForTheNormalOne()
    {
        await using var rig = await RigAsync();
        rig.Routes[SetRoute] = new FakeRoute(HttpStatusCode.InternalServerError, "busy");
        await RunAsync(rig, PlannerRig.Utc(6, 11));
        Assert.Equal(20m, Assert.Single(await StateAsync(rig)).ReturnValue);

        rig.Routes[SetRoute] = new FakeRoute(HttpStatusCode.OK, "[]");
        rig.Routes[HeatPumpRoute] = new FakeRoute(HttpStatusCode.OK, HeatPumpJson.Replace("\"temperature\":20", "\"temperature\":18"));
        await RunAsync(rig, PlannerRig.Utc(6, 11, 15));

        var record = Assert.Single(await StateAsync(rig));
        Assert.Equal(18m, record.AppliedValue);
        Assert.Equal(20m, record.ReturnValue);
    }

    [Fact]
    public async Task WhatWasChanged_IsKeptInTheStateFile_SoARestartStillPutsItBack()
    {
        await using var rig = await RigAsync();
        await RunAsync(rig, PlannerRig.Utc(6, 11));

        // A store made after a restart reads the same file.
        var restarted = new AdjustmentStateStore(rig.Get<GrubblingSettings>());

        var record = Assert.Single(await restarted.ListAsync());
        Assert.Equal(20m, record.ReturnValue);
        Assert.Equal(PlannerRig.Utc(6, 12), record.StepEndUtc);
    }

    [Fact]
    public async Task ALowering_WhileTheGuardIsBreached_IsSkipped_AndLoggedOnce()
    {
        await using var rig = await RigAsync();
        rig.Routes[GuardRoute] = GuardAt("18.5");

        await RunAsync(rig, PlannerRig.Utc(6, 11));
        await RunAsync(rig, PlannerRig.Utc(6, 11, 5));

        Assert.Empty(ServiceCalls(rig));
        var entry = Assert.Single(await LogAsync(rig, LogKinds.Skipped));
        Assert.Equal("Skipped 12:00–13:00: Living room is 18.5 °C, under 19 °C.", entry.Message);
    }

    [Fact]
    public async Task ASkippedStep_IsApplied_WhenTheGuardRecovers()
    {
        await using var rig = await RigAsync();
        rig.Routes[GuardRoute] = GuardAt("18.5");
        await RunAsync(rig, PlannerRig.Utc(6, 11));

        rig.Routes[GuardRoute] = GuardAt("20.5");
        await RunAsync(rig, PlannerRig.Utc(6, 11, 10));

        Assert.Equal([SetCall], ServiceCalls(rig));
        Assert.Contains("\"temperature\":18", LastServiceBody(rig));
    }

    [Fact]
    public async Task ALoweringAlreadyInPlace_EndsEarly_WhenTheGuardDrops()
    {
        await using var rig = await RigAsync();
        await RunAsync(rig, PlannerRig.Utc(6, 11));

        rig.Routes[GuardRoute] = GuardAt("18.5");
        await RunAsync(rig, PlannerRig.Utc(6, 11, 20));

        Assert.Equal([SetCall, SetCall], ServiceCalls(rig));
        Assert.Contains("\"temperature\":20", LastServiceBody(rig));
        var ended = Assert.Single(await StateAsync(rig));
        Assert.True(ended.EndedEarly);
        Assert.Null(ended.ReturnValue);
        Assert.Single(await RanWithMessageAsync(rig, "Ended early: Living room is 18.5 °C, under 19 °C."));
    }

    [Fact]
    public async Task ARaise_WhileASensorIsOverTheUpperLimit_IsSkipped()
    {
        await using var rig = await RaiseRigAsync();
        rig.Routes[GuardRoute] = GuardAt("21.5");

        await RunAsync(rig, PlannerRig.Utc(6, 11));

        Assert.Empty(ServiceCalls(rig));
        var entry = Assert.Single(await LogAsync(rig, LogKinds.Skipped));
        Assert.Equal("Skipped 12:00–13:00: Living room is 21.5 °C, over 21 °C.", entry.Message);
    }

    [Fact]
    public async Task ARaiseAlreadyInPlace_EndsEarly_WhenASensorGoesOverTheUpperLimit()
    {
        await using var rig = await RaiseRigAsync();
        await RunAsync(rig, PlannerRig.Utc(6, 11));

        rig.Routes[GuardRoute] = GuardAt("21.5");
        await RunAsync(rig, PlannerRig.Utc(6, 11, 20));

        Assert.Equal([SetCall, SetCall], ServiceCalls(rig));
        Assert.Contains("\"temperature\":20", LastServiceBody(rig));
        Assert.True(Assert.Single(await StateAsync(rig)).EndedEarly);
        Assert.Single(await RanWithMessageAsync(rig, "Ended early: Living room is 21.5 °C, over 21 °C."));
    }

    // The heat pump at 20 °C is planned up to 21 °C from 12:00 to 13:00, and never raised while the living room is over 21 °C.
    static async Task<PlannerRig> RaiseRigAsync()
    {
        var rig = await RigAsync();
        await EditAdjustmentAsync(rig, adjustment => adjustment.GuardAbove = 21m);
        var raise = Plan() with { Steps = [Plan().Steps[0] with { Value = 21m, Reason = "Pre-heat before the expensive stretch" }] };
        await rig.Get<DayPlanStore>().SaveAsync(raise);
        return rig;
    }

    // A water tank guards itself: its own current_temperature is the reading, not its state, which is a mode.
    [Fact]
    public async Task AGuardThatIsTheDeviceItself_ReadsItsCurrentTemperature()
    {
        await using var rig = await RigAsync();
        await EditAdjustmentAsync(rig, adjustment =>
        {
            adjustment.GuardSensorIds = [HeatPump];
            adjustment.GuardBelow = 19m;
        });

        await RunAsync(rig, PlannerRig.Utc(6, 11));

        Assert.Equal([SetCall], ServiceCalls(rig));
    }

    [Fact]
    public async Task AGuardThatIsTheDeviceItself_SkipsTheLowering_WhenItsCurrentTemperatureIsUnder()
    {
        await using var rig = await RigAsync();
        await EditAdjustmentAsync(rig, adjustment =>
        {
            adjustment.GuardSensorIds = [HeatPump];
            adjustment.GuardBelow = 19m;
        });
        rig.Routes[HeatPumpRoute] = new FakeRoute(HttpStatusCode.OK, HeatPumpJson.Replace("20.4", "18.5"));

        await RunAsync(rig, PlannerRig.Utc(6, 11));

        Assert.Empty(ServiceCalls(rig));
        var entry = Assert.Single(await LogAsync(rig, LogKinds.Skipped));
        Assert.Equal("Skipped 12:00–13:00: Heat pump is 18.5 °C, under 19 °C.", entry.Message);
    }

    // The step runs 12:00–13:00 local and the ready time is 14:00, so its lead window opens at 12:00. A lowering that
    // is running when the window opens is ended on the first pass after it opens.
    [Fact]
    public async Task ALoweringRunning_WhenTheLeadWindowOpens_IsEndedEarly()
    {
        await using var rig = await RigAsync();
        await EditAdjustmentAsync(rig, adjustment =>
        {
            adjustment.ReadyBy = ["14:00"];
            adjustment.ReadyAtLeast = 19m;
        });
        await RunAsync(rig, PlannerRig.Utc(6, 11));

        await RunAsync(rig, PlannerRig.Utc(6, 11, 5));

        Assert.Equal([SetCall, SetCall], ServiceCalls(rig));
        Assert.Contains("\"temperature\":20", LastServiceBody(rig));
        var ended = Assert.Single(await StateAsync(rig));
        Assert.True(ended.EndedEarly);
        Assert.Single(await RanWithMessageAsync(rig, "Ended early: It holds the setting under 19 °C within 2 hours of 14:00, when it must be ready."));
    }

    // The agents that wait for a lowering that ended early hear about it, with the device and the reason the timeline gives.
    [Fact]
    public async Task AnEndedEarlyLowering_IsPublished_ForTheAgents()
    {
        await using var rig = await RigAsync();
        await RunAsync(rig, PlannerRig.Utc(6, 11));

        rig.Routes[GuardRoute] = GuardAt("18.5");
        await RunAsync(rig, PlannerRig.Utc(6, 11, 20));

        var published = Assert.Single(rig.Get<AgentEvents>().Take());
        Assert.Equal(GrubblingEventKinds.LoweringEndedEarly, published.Kind);
        Assert.Equal("Heat pump: Ended early: Living room is 18.5 °C, under 19 °C.", published.Text);
    }

    // On the user's home a guard sensor had no reading for a minute. The lowering ended, and was set again the next minute.
    [Fact]
    public async Task ALoweringThatEndedEarly_IsNotSetAgain_WhenTheGuardRecovers_AndIsForgottenAfterTheStep()
    {
        await using var rig = await RigAsync();
        await RunAsync(rig, PlannerRig.Utc(6, 11));
        rig.Routes[GuardRoute] = GuardAt("unavailable");
        await RunAsync(rig, PlannerRig.Utc(6, 11, 20));

        rig.Routes[GuardRoute] = GuardAt("20.8");
        await RunAsync(rig, PlannerRig.Utc(6, 11, 21));

        Assert.Equal([SetCall, SetCall], ServiceCalls(rig));

        await RunAsync(rig, PlannerRig.Utc(6, 12));

        Assert.Equal([SetCall, SetCall], ServiceCalls(rig));
        Assert.Empty(await StateAsync(rig));
    }

    [Fact]
    public async Task AnUnavailableGuard_CountsAsBreached()
    {
        await using var rig = await RigAsync();
        rig.Routes[GuardRoute] = GuardAt("unavailable");

        await RunAsync(rig, PlannerRig.Utc(6, 11));

        Assert.Empty(ServiceCalls(rig));
        var entry = Assert.Single(await LogAsync(rig, LogKinds.Skipped));
        Assert.Equal("Skipped 12:00–13:00: Living room has no reading.", entry.Message);
    }

    [Fact]
    public async Task AManualSetpointChange_OfAnAdjustmentsDevice_StartsAnOverride()
    {
        await using var rig = await RigAsync();
        var changed = PlannerRig.Utc(6, 11, 30);
        rig.Time.Now = changed;

        var change = new StateChange(HeatPump, Climate(20, changed.AddMinutes(-5)), Climate(22, changed), "ctx");
        await rig.Get<ManualChangeHandler>().HandleAsync(change, default);

        Assert.True(await rig.Get<OverrideTracker>().IsOverriddenAsync(HeatPump, changed));
    }

    [Fact]
    public async Task ThePlannerPass_MakesThePlan_AndCarriesItOut()
    {
        await using var rig = await RigAsync(withPlan: false);
        await rig.UsePricesAsync(PlannerRig.Day(0.9m, (12, 3.1m)), null);
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(PlanAnswer));
        rig.Time.Now = PlannerRig.Utc(6, 11);

        await rig.Get<PlannerService>().PlanDueAsync();

        Assert.Equal([SetCall], ServiceCalls(rig));
        Assert.Contains("\"temperature\":18", LastServiceBody(rig));
        Assert.Single(await RanWithMessageAsync(rig, "Most expensive stretch of the day"));
    }

    // Each lowering that ends writes one check. A skipped step writes none, and a check that cannot be written does not hold
    // the device at the lowered setting.
    [Fact]
    public async Task APutBack_WritesARestoredCheck_WithTheStepAndTheDevice()
    {
        await using var rig = await RigAsync();
        await RunAsync(rig, PlannerRig.Utc(6, 11));

        await RunAsync(rig, PlannerRig.Utc(6, 12));

        var check = Assert.Single(await ChecksAsync(rig));
        Assert.Equal(InstructionId, check.InstructionId);
        Assert.Equal(HeatPump, check.EntityId);
        Assert.Equal(PlannerRig.Utc(6, 11), check.StepStartUtc);
        Assert.Equal(PlannerRig.Utc(6, 12), check.PlannedEndUtc);
        Assert.Equal(PlannerRig.Utc(6, 12), check.EndedUtc);
        Assert.Equal(18m, check.AppliedValue);
        Assert.Equal(20m, check.ReturnValue);
        Assert.Equal(AdjustmentHow.Restored, check.How);
        Assert.False(check.DryRun);
    }

    [Fact]
    public async Task AnEndedEarlyLowering_WritesAnEndedEarlyCheck_WithTheColdestGuardReading()
    {
        await using var rig = await RigAsync();
        rig.SetHistory(PlannerRig.History(("20.8", PlannerRig.Utc(6, 10)), ("18.5", PlannerRig.Utc(6, 11, 15))));
        await RunAsync(rig, PlannerRig.Utc(6, 11));
        rig.Routes[GuardRoute] = GuardAt("18.5");

        await RunAsync(rig, PlannerRig.Utc(6, 11, 20));

        var check = Assert.Single(await ChecksAsync(rig));
        Assert.Equal(AdjustmentHow.EndedEarly, check.How);
        Assert.Equal(PlannerRig.Utc(6, 11, 20), check.EndedUtc);
        Assert.Equal(PlannerRig.Utc(6, 12), check.PlannedEndUtc);
        Assert.Equal(new LowestGuardReading("Living room", 18.5m), check.LowestGuard);
    }

    [Fact]
    public async Task AManualChange_WritesAManualCheck_AndTheDeviceIsLeftAlone()
    {
        await using var rig = await RigAsync();
        await RunAsync(rig, PlannerRig.Utc(6, 11));
        await rig.Get<OverrideTracker>().StartOverrideAsync(HeatPump, PlannerRig.Utc(6, 14));

        await RunAsync(rig, PlannerRig.Utc(6, 12));

        var check = Assert.Single(await ChecksAsync(rig));
        Assert.Equal(AdjustmentHow.Manual, check.How);
        Assert.Equal(PlannerRig.Utc(6, 12), check.EndedUtc);
        Assert.Single(ServiceCalls(rig));
    }

    [Fact]
    public async Task ASkippedStep_WritesNoCheck()
    {
        await using var rig = await RigAsync();
        rig.Routes[GuardRoute] = GuardAt("18.5");
        await RunAsync(rig, PlannerRig.Utc(6, 11));

        await RunAsync(rig, PlannerRig.Utc(6, 12));

        Assert.Empty(await ChecksAsync(rig));
    }

    [Fact]
    public async Task AHistoryThatFails_StillWritesTheCheck_WithNoLowestGuard()
    {
        await using var rig = await RigAsync();
        rig.SetHistoryFailure();
        await RunAsync(rig, PlannerRig.Utc(6, 11));

        await RunAsync(rig, PlannerRig.Utc(6, 12));

        var check = Assert.Single(await ChecksAsync(rig));
        Assert.Null(check.LowestGuard);
        Assert.Equal(AdjustmentHow.Restored, check.How);
    }

    [Fact]
    public async Task ACheckThatCannotBeWritten_DoesNotStopThePutBack()
    {
        await using var rig = await RigAsync();
        await RunAsync(rig, PlannerRig.Utc(6, 11));

        // A folder where the check file belongs, so writing the check fails.
        Directory.CreateDirectory(Path.Combine(rig.App.DataDirectory, "adjustment-checks.json"));
        await RunAsync(rig, PlannerRig.Utc(6, 12));

        Assert.Equal([SetCall, SetCall], ServiceCalls(rig));
        Assert.Contains("\"temperature\":20", LastServiceBody(rig));
        Assert.Empty(await StateAsync(rig));
    }

    // The check reads the prices the planner read: the lowering's own hour, and the whole local day.
    [Fact]
    public async Task TheCheck_HoldsThePriceDuringTheLowering_AndTheDaysAverage()
    {
        await using var rig = await RigAsync();
        await rig.Get<PriceHistory>().MergeAsync(DayOfPrices(), "SEK/kWh");
        await RunAsync(rig, PlannerRig.Utc(6, 11));

        rig.Time.Now = PlannerRig.Utc(6, 12);
        await rig.Get<AdjustmentRunner>().RunAsync(Zone, "SEK/kWh", CancellationToken.None);

        var check = Assert.Single(await ChecksAsync(rig));
        Assert.Equal(1.55m, check.AveragePrice);
        Assert.Equal(1.21m, Math.Round(check.DayAveragePrice!.Value, 2));
        Assert.Equal("SEK/kWh", check.Unit);
    }

    // A day of prices at 1.20 an hour, with 1.55 for the hour of the lowering, 11:00–12:00 UTC.
    static List<PriceSlot> DayOfPrices()
    {
        return Enumerable.Range(0, 24)
            .Select(hour => new PriceSlot(
                PlannerRig.FridayStartUtc.AddHours(hour),
                PlannerRig.FridayStartUtc.AddHours(hour + 1),
                hour == 12 ? 1.55m : 1.20m))
            .ToList();
    }

    static async Task<List<AdjustmentCheck>> ChecksAsync(PlannerRig rig)
    {
        return await rig.Get<AdjustmentCheckStore>().LoadAllAsync();
    }

    // The home with one adjustment on the heat pump, a guard sensor, and by default a plan with the 12:00 step. Dry run is
    // off, because the settings of a test app start with it on, and these tests check the calls that really go out.
    static async Task<PlannerRig> RigAsync(bool dryRun = false, bool withPlan = true)
    {
        var rig = new PlannerRig(changeSettings: settings => settings.DryRun = dryRun);
        rig.Routes["/api/states"] = new FakeRoute(HttpStatusCode.OK, HomeStates);
        rig.Routes[HeatPumpRoute] = new FakeRoute(HttpStatusCode.OK, HeatPumpJson);
        rig.Routes[GuardRoute] = GuardAt("20.8");

        await rig.Get<InstructionStore>().SaveAsync(new Instruction
        {
            Id = InstructionId,
            Text = "Keep the heat pump low when it is expensive",
            Summary = "Heat pump low when expensive",
            Status = InstructionStatus.Active,
            Adjustment = new Adjustment
            {
                EntityId = HeatPump,
                MinValue = 17,
                MaxValue = 21,
                GuardSensorIds = ["sensor.vardagsrum"],
                GuardBelow = 19m,
                Intent = "Save money when electricity is expensive"
            }
        });

        if (withPlan)
        {
            await rig.Get<DayPlanStore>().SaveAsync(Plan());
        }

        return rig;
    }

    // One step: 18 °C from 12:00 to 13:00 local, for the heat pump.
    static DayPlan Plan()
    {
        return new DayPlan(
            Day: new DateOnly(2026, 11, 6),
            MadeAtUtc: PlannerRig.NowUtc,
            Trigger: "First plan",
            Outlook: "Expensive at noon.",
            Steps: [new DayPlanStep(InstructionId, HeatPump, PlannerRig.Utc(6, 11), PlannerRig.Utc(6, 12), 18m, "Most expensive stretch of the day")],
            Struck: [],
            Watch: [],
            FromAi: true,
            ModelName: "Test AI · test-model",
            PriceFingerprint: "prices",
            AdjustmentsKey: "abc12345:1");
    }

    static string PlanAnswer => $$"""{"outlook":"Expensive at noon.","steps":[{"instructionId":"{{InstructionId}}","date":"2026-11-06","start":"12:00","end":"13:00","value":18,"reason":"Most expensive stretch of the day"}],"watch":[]}""";

    static FakeRoute GuardAt(string state)
    {
        var json = $$$"""{"entity_id":"sensor.vardagsrum","state":"{{{state}}}","attributes":{"friendly_name":"Living room","device_class":"temperature"}}""";
        return new FakeRoute(HttpStatusCode.OK, json);
    }

    static EntityState Climate(decimal target, DateTimeOffset changed)
    {
        return new EntityState
        {
            EntityId = HeatPump,
            State = "heat",
            Attributes = new Dictionary<string, JsonElement> { ["temperature"] = JsonSerializer.SerializeToElement(target) },
            LastChanged = changed
        };
    }

    static async Task RunAsync(PlannerRig rig, DateTimeOffset nowUtc)
    {
        rig.Time.Now = nowUtc;
        await rig.Get<AdjustmentRunner>().RunAsync(Zone, null, CancellationToken.None);
    }

    // Changes the one adjustment of the rig, the way the user's edit saves it.
    static async Task EditAdjustmentAsync(PlannerRig rig, Action<Adjustment> edit)
    {
        var store = rig.Get<InstructionStore>();
        var instruction = (await store.ListAsync()).Single();
        edit(instruction.Adjustment!);
        await store.SaveAsync(instruction);
    }

    static async Task PauseAsync(PlannerRig rig)
    {
        var store = rig.Get<InstructionStore>();
        var instruction = (await store.ListAsync()).Single();
        instruction.Status = InstructionStatus.Paused;
        await store.SaveAsync(instruction);
    }

    static List<string> ServiceCalls(PlannerRig rig)
    {
        return rig.App.HomeHandler.Calls
            .Where(call => call.StartsWith("POST /api/services/", StringComparison.Ordinal))
            .ToList();
    }

    // The body of the last service call. Other requests after it, such as the clock's read, have no body of their own.
    static string LastServiceBody(PlannerRig rig)
    {
        var handler = rig.App.HomeHandler;
        var bodies = handler.Calls
            .Zip(handler.Bodies)
            .Where(pair => pair.First.StartsWith("POST /api/services/", StringComparison.Ordinal))
            .Select(pair => pair.Second)
            .ToList();

        return bodies[^1];
    }

    static async Task<List<AdjustmentRecord>> StateAsync(PlannerRig rig)
    {
        return await rig.Get<AdjustmentStateStore>().ListAsync();
    }

    // The action log's entries of one kind, newest first.
    static async Task<List<LogEntry>> LogAsync(PlannerRig rig, string kind)
    {
        var entries = await rig.Get<ActionLog>().ListAsync(ActionLog.MaxEntries);
        return entries.Where(entry => entry.Kind == kind).ToList();
    }

    static async Task<List<LogEntry>> RanWithMessageAsync(PlannerRig rig, string message)
    {
        var entries = await LogAsync(rig, LogKinds.Ran);
        return entries.Where(entry => entry.Message == message).ToList();
    }
}
