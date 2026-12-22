using Grubbling.Checks;
using Grubbling.HomeModel;
using Grubbling.Planner;
using Grubbling.Solar;
using Grubbling.Tests.Fakes;
using Xunit;
using static Grubbling.Tests.Fakes.PlannerRig;

namespace Grubbling.Tests.Solar;

// A run in the sun must be judged by the prices it was planned with. The clock starts at 10:00 UTC on 6 November.
public sealed class SunnyPricesTests
{
    const string Unit = "SEK/kWh";

    static readonly PriceList Grid = new([Slot(9), Slot(10), Slot(11), Slot(12)], Unit);

    [Fact]
    public async Task ThePlansSunnyPrices_TakeTheGridsPlace_OnlyForThatGoalAndUnit()
    {
        await using var rig = new PlannerRig();
        var store = rig.Get<SunnyPrices>();
        await store.SavePlanAsync("a", Grid, Sun(11), default);

        Assert.Equal([1.00m, 1.00m, 0.20m, 1.00m], await PricesAsync(store, "a", Unit));
        Assert.Equal([1.00m, 1.00m, 1.00m, 1.00m], await PricesAsync(store, "b", Unit));
        Assert.Equal([1.00m, 1.00m, 1.00m, 1.00m], await PricesAsync(store, "a", "EUR/kWh"));
    }

    [Fact]
    public async Task ANewPlan_KeepsWhatIsOver_AndReplacesWhatIsToCome()
    {
        await using var rig = new PlannerRig();
        var store = rig.Get<SunnyPrices>();
        await store.SavePlanAsync("a", Grid, Sun(10, 12), default);

        rig.Time.Now = Utc(6, 11, 30);
        await store.SavePlanAsync("a", Grid, power: null, default);

        Assert.Equal([1.00m, 0.20m, 1.00m, 1.00m], await PricesAsync(store, "a", Unit));
    }

    [Fact]
    public async Task ACheck_CountsTheSun_InThePriceTheCostAndTheSaving()
    {
        await using var rig = new PlannerRig(Utc(6, 5));
        await rig.UsePricesAsync(Day(1.00m), Day(1.00m));
        await rig.Get<HomeStore>().SaveProfileAsync(new DeviceProfile { EntityId = Heater, PowerKw = 2 });
        var goal = await rig.SaveGoalAsync(runHours: 1, readyBy: ["06:00"], activatedUtc: Utc(6, 5));

        // A pass keeps the prices and plans without sun. Then the goal is planned with sun at 11:00 UTC.
        await rig.Get<PlannerService>().PlanDueAsync();
        var prices = await rig.Get<PriceHistory>().ListAsync(Unit);
        await rig.Get<SunnyPrices>().SavePlanAsync(goal.Id, new PriceList(prices, Unit), Sun(11), default);

        // The deadline is 05:00 UTC the next day, and it is checked some minutes after.
        rig.SetHistory(History(("off", Utc(6, 5)), ("on", Utc(6, 11)), ("off", Utc(6, 12))));
        rig.Time.Now = Utc(7, 5, 6);
        await rig.Get<PlannerService>().PlanDueAsync();

        var check = Assert.Single(await rig.Get<GoalCheckStore>().LoadAllAsync());
        Assert.True(check.CountsSun);
        Assert.Equal(0.20m, check.AveragePrice);
        Assert.Equal(0.20m, check.BestAveragePrice);
        Assert.Equal(0.40m, check.Cost);

        // 23 hours at 1.00 and one at 0.20 is the average the run is measured against.
        Assert.Equal(2 * (23.20m / 24 - 0.20m), check.Saved!.Value, precision: 6);
    }

    static async Task<List<decimal>> PricesAsync(SunnyPrices store, string goalId, string unit)
    {
        var slots = await store.PutOnAsync(Grid.Slots, goalId, unit, default);
        return slots.Select(slot => slot.Price).ToList();
    }

    // A 2 kW device with sun enough for all of it in the given hours, and 0.20 for sold electricity.
    static PlanPower Sun(params int[] hours)
    {
        var sun = hours.Select(hour => new SolarHour(Utc(6, hour), 5m)).ToList();
        return new PlanPower(2, null, [], new SolarPlan(sun, HomeUseKw: 0, SellPrice: 0.20m));
    }

    static PriceSlot Slot(int hour) => new(Utc(6, hour), Utc(6, hour + 1), 1.00m);
}
