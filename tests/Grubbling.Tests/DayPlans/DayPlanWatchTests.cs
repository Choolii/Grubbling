using System.Net;
using Grubbling.DayPlans;
using Grubbling.Executor;
using Grubbling.Llm;
using Grubbling.Planner;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.DayPlans;

// The watch list through the day plan: a watched temperature that comes true starts a new plan, once, after the hold.
// The plan is made with a fake AI, and the states are changed through the fake Home Assistant.
public sealed class DayPlanWatchTests
{
    const string HeatPump = "climate.heat_pump";
    const string Sensor = "sensor.vardagsrum";
    const string SensorRoute = "/api/states/sensor.vardagsrum";

    // The reason the AI gives for the watch item. It becomes the trigger of the plan made because of it.
    const string Reason = "Living room near its limit";

    static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");

    [Fact]
    public async Task AWatchedCrossing_MakesANewPlan_OnceTheHoldHasPassed()
    {
        await using var rig = await RigAsync("20.8");
        var instruction = await SaveAdjustmentAsync(rig);
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(WatchingAnswer(instruction.Id)));
        await RunAsync(rig);

        SetSensor(rig, "20.4");
        rig.Time.Now = rig.Time.Now.AddMinutes(5);
        await RunAsync(rig);
        Assert.Single(rig.App.LlmHandler.Calls);

        rig.Time.Now = rig.Time.Now.AddMinutes(10);
        await RunAsync(rig);

        Assert.Equal(2, rig.App.LlmHandler.Calls.Count);
        var plan = await Store(rig).LoadAsync();
        Assert.Equal($"Watched: {Reason}", plan!.Trigger);
    }

    [Fact]
    public async Task AWatchedCrossing_FiresOnce()
    {
        await using var rig = await RigAsync("20.8");
        var instruction = await SaveAdjustmentAsync(rig);
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(WatchingAnswer(instruction.Id)));
        await RunAsync(rig);
        SetSensor(rig, "20.4");
        rig.Time.Now = rig.Time.Now.AddMinutes(15);
        await RunAsync(rig);

        // The sensor stays under the limit. The new plan was made while it was true, so it does not fire again.
        rig.Time.Now = rig.Time.Now.AddMinutes(30);
        await RunAsync(rig);

        Assert.Equal(2, rig.App.LlmHandler.Calls.Count);
    }

    [Fact]
    public async Task AConditionAlreadyTrueWhenThePlanWasMade_DoesNotFire()
    {
        await using var rig = await RigAsync("20.4");
        var instruction = await SaveAdjustmentAsync(rig);
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(WatchingAnswer(instruction.Id)));
        await RunAsync(rig);

        rig.Time.Now = rig.Time.Now.AddHours(1);
        await RunAsync(rig);

        Assert.Single(rig.App.LlmHandler.Calls);
        Assert.Equal("First plan", (await Store(rig).LoadAsync())!.Trigger);
    }

    [Fact]
    public async Task AWatchedCrossing_WithinTheHold_WaitsForALaterPass()
    {
        await using var rig = await RigAsync("20.8");
        var instruction = await SaveAdjustmentAsync(rig);
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(WatchingAnswer(instruction.Id)));
        await RunAsync(rig);

        SetSensor(rig, "20.4");
        rig.Time.Now = rig.Time.Now.AddMinutes(14);
        await RunAsync(rig);

        Assert.Single(rig.App.LlmHandler.Calls);
    }

    [Fact]
    public async Task TheEvent_ReachesTheAi_AsWhatHappened()
    {
        await using var rig = await RigAsync("20.8");
        var instruction = await SaveAdjustmentAsync(rig);
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(WatchingAnswer(instruction.Id)));
        await RunAsync(rig);

        SetSensor(rig, "20.4");
        rig.Time.Now = rig.Time.Now.AddMinutes(15);
        await RunAsync(rig);

        // The reply is JSON with its own escapes, so only the plain words of the event are looked for.
        Assert.Contains("Living room is 20.4", rig.App.LlmHandler.Body);
        Assert.Contains("under 20.5.", rig.App.LlmHandler.Body);
    }

    [Fact]
    public async Task TheFirstPlanOfAnAdjustment_HasNoEvent()
    {
        await using var rig = await RigAsync("20.8");
        var instruction = await SaveAdjustmentAsync(rig);
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(WatchingAnswer(instruction.Id)));

        await RunAsync(rig);

        // The prompt names the event key, so the event's words are what is looked for: there is none on a first plan.
        Assert.DoesNotContain("under 20.5.", rig.App.LlmHandler.Body);
    }

    // The home with the heat pump and a living room sensor that reads sensorState. Prices for today only.
    static async Task<PlannerRig> RigAsync(string sensorState)
    {
        var rig = new PlannerRig();
        rig.Routes["/api/states"] = new FakeRoute(HttpStatusCode.OK, HomeStates(sensorState));
        rig.Routes[SensorRoute] = SensorAt(sensorState);
        rig.Routes["/api/states/climate.heat_pump"] = new FakeRoute(HttpStatusCode.OK,
            """{"entity_id":"climate.heat_pump","state":"heat","attributes":{"friendly_name":"Heat pump","temperature":20}}""");
        await rig.UsePricesAsync(PlannerRig.Day(0.9m, (12, 3.1m)), null);
        return rig;
    }

    // Changes the sensor both in the list the plan reads and in the single state the watch reads.
    static void SetSensor(PlannerRig rig, string state)
    {
        rig.Routes["/api/states"].Replace(HomeStates(state));
        rig.Routes[SensorRoute].Replace(SensorJson(state));
    }

    static string HomeStates(string sensorState)
    {
        return $$$"""
            [
              {"entity_id":"climate.heat_pump","state":"heat","attributes":{"friendly_name":"Heat pump","temperature":20,"current_temperature":20.4,"min_temp":5,"max_temp":30}},
              {"entity_id":"sensor.vardagsrum","state":"{{{sensorState}}}","attributes":{"friendly_name":"Living room","device_class":"temperature","unit_of_measurement":"°C"}},
              {"entity_id":"sensor.ute","state":"-2.5","attributes":{"friendly_name":"Outdoor temperature","device_class":"temperature","unit_of_measurement":"°C"}}
            ]
            """;
    }

    static FakeRoute SensorAt(string state)
    {
        return new FakeRoute(HttpStatusCode.OK, SensorJson(state));
    }

    static string SensorJson(string state)
    {
        return $$$"""{"entity_id":"sensor.vardagsrum","state":"{{{state}}}","attributes":{"friendly_name":"Living room","device_class":"temperature","unit_of_measurement":"°C"}}""";
    }

    // The AI's answer with one watch item: the living room sensor, under 20.5 °C.
    static string WatchingAnswer(string instructionId)
    {
        return $$"""{"outlook":"Expensive at noon.","steps":[{"instructionId":"{{instructionId}}","date":"2026-11-06","start":"12:00","end":"13:00","value":18,"reason":"Most expensive stretch of the day"}],"watch":[{"entityId":"sensor.vardagsrum","below":20.5,"reason":"{{Reason}}"}]}""";
    }

    static async Task<Instruction> SaveAdjustmentAsync(PlannerRig rig)
    {
        var instruction = new Instruction
        {
            Text = "Keep the heat pump low when it is expensive",
            Summary = "Heat pump low when expensive",
            Status = InstructionStatus.Active,
            Adjustment = new Adjustment
            {
                EntityId = HeatPump,
                MinValue = 17,
                MaxValue = 21,
                GuardSensorIds = [Sensor],
                GuardBelow = 19m,
                Intent = "Save money when electricity is expensive"
            }
        };

        await rig.Get<InstructionStore>().SaveAsync(instruction);
        return instruction;
    }

    static async Task RunAsync(PlannerRig rig)
    {
        var prices = await rig.Get<PriceSource>().ReadAsync();
        await rig.Get<DayPlanRunner>().RunDueAsync(Zone, prices, default);
    }

    static DayPlanStore Store(PlannerRig rig)
    {
        return rig.Get<DayPlanStore>();
    }
}
