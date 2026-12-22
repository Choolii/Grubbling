using System.Net;
using Grubbling.DayPlans;
using Grubbling.HomeModel;
using Grubbling.Planner;
using Grubbling.Rules;
using Grubbling.Solar;
using Grubbling.Tests.Fakes;
using Xunit;
using static Grubbling.Tests.Fakes.PlannerRig;

namespace Grubbling.Tests.DayPlans;

// The day plan and the goals share the home's power limit and its sun. The clock starts at 10:00 UTC on 6 November.
public sealed class DayPlanPowerTests
{
    const string Charger = "switch.charger";

    static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");

    // 19:00 local is cheapest and 20:00 is next. In UTC they are 18:00 and 19:00.
    [Theory]
    [InlineData(8, 19)] // 2 kW and 7 kW are over the limit, so the goal gives way.
    [InlineData(10, 18)]
    [InlineData(null, 18)]
    public async Task AGoalKeepsClearOfTheDayPlansCharger_UnderTheLimit(int? maxKw, int expectedHour)
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(Day(0.90m, (19, 0.10m), (20, 0.20m)), Day(0.90m));
        await rig.Get<HomeStore>().SaveProfileAsync(new DeviceProfile { EntityId = Heater, PowerKw = 2 });
        await rig.Get<HomeStore>().SetEnergyAsync(new EnergySettings { MaxPowerKw = maxKw });
        await rig.SaveGoalAsync(runHours: 1);
        var charging = await SaveChargingAsync(rig);

        // The goal has its plan before the day plan is made, and must be planned again.
        await rig.Get<PlannerService>().PlanDueAsync();
        await SaveDayPlanAsync(rig, charging, Utc(6, 18));
        await rig.Get<PlannerService>().PlanDueAsync();

        var plan = Assert.Single(rig.Get<PlannerStatus>().List());
        Assert.Equal(Utc(6, expectedHour), plan.Blocks[0].StartUtc);
    }

    [Fact]
    public void ANewSetting_HasNoKnownDraw_AndAGoalsOwnDeviceIsLeftOut()
    {
        var home = new HomeData { Energy = new EnergySettings { MaxPowerKw = 8 }, Devices = [new DeviceProfile { EntityId = Charger, PowerKw = 7 }] };
        var setting = new Instruction { Id = "a", Adjustment = new Adjustment { EntityId = Charger } };
        var runs = new Instruction { Id = "a", Adjustment = new Adjustment { EntityId = Charger, Runs = new AdjustmentRuns() } };
        var plan = PlanWith("a", Utc(6, 18));

        Assert.Empty(DayPlanLoads.Of(plan, [setting], home, exceptEntityId: null));
        Assert.Empty(DayPlanLoads.Of(plan, [runs], home, exceptEntityId: Charger));
        Assert.Equal(7m, Assert.Single(DayPlanLoads.Of(plan, [runs], home, exceptEntityId: null)).PowerKw);
    }

    [Fact]
    public void TheDayPlansCharger_DoesNotTakeTheGoalsSun()
    {
        var charging = new PlannedLoad(Utc(6, 11), Utc(6, 12), 7, FromDayPlan: true);
        var power = new PlanPower(2, 8, [charging], new SolarPlan([new SolarHour(Utc(6, 11), 5m)], HomeUseKw: 0, SellPrice: 0.20m));

        Assert.Equal(0.20m, SolarPrices.Of([new PriceSlot(Utc(6, 11), Utc(6, 12), 1.00m)], power)[0].Price);
    }

    [Fact]
    public void TheSun_IsWhatTheHomeAndTheGoalsLeave_ForTodayAndTomorrow()
    {
        List<SolarHour> hours =
        [
            new(Utc(6, 9), 4m), // Over.
            new(Utc(6, 11), 5m),
            new(Utc(6, 12), 5m), // A goal runs for half of it.
            new(Utc(6, 13), 0.4m), // The home takes it all.
            new(Utc(7, 11), 3m),
            new(Utc(8, 11), 3m) // Later than any step can be.
        ];
        var goalRun = new PlannedLoad(Utc(6, 12), Utc(6, 12, 30), 3);

        var input = DayPlanSolar.Of(new SolarPlan(hours, HomeUseKw: 0.5m, SellPrice: 0.20m), [goalRun], NowUtc, Zone);

        Assert.Equal(0.20m, input!.SellPrice);
        Assert.Equal([new DateOnly(2026, 11, 6), new DateOnly(2026, 11, 7)], input.Days.Select(day => day.Date));
        Assert.Equal(new Dictionary<string, decimal> { ["12"] = 4.5m, ["13"] = 1.5m }, input.Days[0].Hours);
        Assert.Equal(new Dictionary<string, decimal> { ["12"] = 2.5m }, input.Days[1].Hours);
    }

    [Fact]
    public void WithoutSunLeft_TheAiIsToldNothing()
    {
        Assert.Null(DayPlanSolar.Of(null, [], NowUtc, Zone));
        Assert.Null(DayPlanSolar.Of(new SolarPlan([new SolarHour(Utc(6, 11), 0.5m)], HomeUseKw: 0.5m, SellPrice: 0), [], NowUtc, Zone));
    }

    static async Task<Instruction> SaveChargingAsync(PlannerRig rig)
    {
        rig.Routes["/api/states/" + Charger] = new FakeRoute(HttpStatusCode.OK, """{"entity_id":"switch.charger","state":"off","attributes":{} }""");
        var instruction = new Instruction
        {
            Text = "Charge the car when it is cheap",
            Status = InstructionStatus.Active,
            Adjustment = new Adjustment { EntityId = Charger, Quota = new AdjustmentQuota { Amount = 20, PerHour = 7, MeterSensorId = "sensor.charger_energy" } }
        };
        await rig.Get<InstructionStore>().SaveAsync(instruction);
        return instruction;
    }

    // Saved last, so the planner's own day plan, which has no AI here, does not replace it before the goals read it.
    static Task SaveDayPlanAsync(PlannerRig rig, Instruction charging, DateTimeOffset startUtc)
    {
        return rig.Get<DayPlanStore>().SaveAsync(PlanWith(charging.Id, startUtc));
    }

    static DayPlan PlanWith(string instructionId, DateTimeOffset startUtc)
    {
        var step = new DayPlanStep(instructionId, Charger, startUtc, startUtc.AddHours(1), 0, "Cheapest hour", TurnsOn: true);
        return new DayPlan(new DateOnly(2026, 11, 6), NowUtc, "First plan", "Cheap tonight.", [step], [], [], true, null, "", "");
    }
}
