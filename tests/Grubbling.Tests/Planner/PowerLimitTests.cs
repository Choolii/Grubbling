using System.Net;
using Grubbling.HomeModel;
using Grubbling.Planner;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;
using static Grubbling.Tests.Fakes.PlannerRig;

namespace Grubbling.Tests.Planner;

// Two goals that would both take the cheapest hour, with and without a limit on what they may draw together.
public sealed class PowerLimitTests
{
    const string Washer = "switch.washer";

    // 19:00 local is cheapest and 20:00 is next. In UTC they are 18:00 and 19:00.
    static readonly decimal[] CheapTonight = Day(0.90m, (19, 0.10m), (20, 0.20m));

    [Fact]
    public async Task WithoutALimit_BothTakeTheCheapestHour()
    {
        await using var rig = await RigAsync(maxKw: null);

        Assert.Equal([Utc(6, 18), Utc(6, 18)], await StartsAsync(rig));
    }

    [Fact]
    public async Task WithALimit_TheyTakeOneHourEach()
    {
        await using var rig = await RigAsync(maxKw: 4);

        Assert.Equal([Utc(6, 18), Utc(6, 19)], await StartsAsync(rig));
    }

    [Fact]
    public async Task ANewLimit_PlansTheGoalsAgain_AndTheyStillKeepApart()
    {
        await using var rig = await RigAsync(maxKw: null);
        await StartsAsync(rig);

        await SetLimitAsync(rig, 4);

        Assert.Equal([Utc(6, 18), Utc(6, 19)], await StartsAsync(rig));
    }

    [Fact]
    public async Task ALimitOverBothDevices_ChangesNothing()
    {
        await using var rig = await RigAsync(maxKw: 5);

        Assert.Equal([Utc(6, 18), Utc(6, 18)], await StartsAsync(rig));
    }

    [Fact]
    public void WhenNothingFitsUnderTheLimit_TheDeadlineWins_AndTheLineSaysSo()
    {
        var slots = Enumerable.Range(11, 3).Select(hour => new PriceSlot(Utc(6, hour), Utc(6, hour + 1), hour)).ToList();
        var power = new PlanPower(3, 4, [new PlannedLoad(Utc(6, 11), Utc(6, 13), 2)]);
        var context = new PlanContext("Heater", TimeZoneInfo.Utc, NowUtc, new PriceList(slots, null), OneRun: false, power);
        var window = new GoalWindow(DeadlineUtc: Utc(6, 14), StartUtc: Utc(6, 11));

        var fits = WindowDecision.Decide(window, TimeSpan.FromHours(1), context);
        var tooLong = WindowDecision.Decide(window, TimeSpan.FromHours(2), context);

        Assert.Equal(Utc(6, 13), Assert.Single(fits.Blocks).StartUtc);
        Assert.DoesNotContain("power limit", fits.Line);
        Assert.Equal(Utc(6, 11), Assert.Single(tooLong.Blocks).StartUtc);
        Assert.Contains("goes over the power limit", tooLong.Line);
    }

    // The starts, earliest first. Which goal gets the cheapest hour does not matter here.
    static async Task<List<DateTimeOffset>> StartsAsync(PlannerRig rig)
    {
        await rig.Get<PlannerService>().PlanDueAsync();
        return rig.Get<PlannerStatus>().List().SelectMany(plan => plan.Blocks).Select(block => block.StartUtc).Order().ToList();
    }

    static async Task<PlannerRig> RigAsync(decimal? maxKw)
    {
        var rig = new PlannerRig();
        rig.Routes["/api/states/" + Washer] = new FakeRoute(HttpStatusCode.OK, """{"entity_id":"switch.washer","state":"off","attributes":{} }""");
        await rig.UsePricesAsync(CheapTonight, Day(0.90m));
        await rig.SaveGoalAsync(runHours: 1);
        await rig.SaveGoalAsync(runHours: 1, entityId: Washer);

        var home = rig.Get<HomeStore>();
        await home.SaveProfileAsync(new DeviceProfile { EntityId = Heater, PowerKw = 3 });
        await home.SaveProfileAsync(new DeviceProfile { EntityId = Washer, PowerKw = 2 });
        await SetLimitAsync(rig, maxKw);
        return rig;
    }

    static Task SetLimitAsync(PlannerRig rig, decimal? maxKw)
    {
        return rig.Get<HomeStore>().SetEnergyAsync(new EnergySettings { MaxPowerKw = maxKw });
    }
}
