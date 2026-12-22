using Grubbling.Executor;
using Grubbling.Planner;
using Grubbling.Tests.Fakes;
using Xunit;
using static Grubbling.Tests.Fakes.PlannerRig;

namespace Grubbling.Tests.Planner;

// What a plan writes down about itself: the need, the times it chose, the prices behind them, and why it waited or had no
// prices. Only numbers the planner already had are written, so the log says what the plan really did.
public sealed class PlanLogTests
{
    // Tonight 19:00 to 21:00 is cheap. Tomorrow is flat.
    static readonly decimal[] CheapTonight = Day(0.90m, (19, 0.10m), (20, 0.10m));

    [Fact]
    public async Task APlan_LogsItsNeedTheChosenTimesAndTheAveragePrices()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(CheapTonight, Day(0.90m));
        await rig.SaveGoalAsync(runHours: 2);

        await rig.Get<PlannerService>().PlanDueAsync();

        var entry = Assert.Single(await rig.PlanLogAsync());
        Assert.Contains(new LogDetail("Deadline", "Sat 06:30"), entry.Details!);
        Assert.Contains(new LogDetail("Need", "2 h"), entry.Details!);
        Assert.Contains(new LogDetail("Chosen", "19:00–21:00"), entry.Details!);
        Assert.Contains(entry.Details!, detail => detail.Label == "Average price" && detail.Value.StartsWith("0.10 SEK/kWh, window ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task APlan_LogsTheBlocksItChose_AsTheLocalHoursOfThePrices()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(CheapTonight, Day(0.90m));
        await rig.SaveGoalAsync(runHours: 2);

        await rig.Get<PlannerService>().PlanDueAsync();

        // 19:00 local on Friday is 18:00 UTC, and 21:00 local is 20:00 UTC.
        var block = Assert.Single((await rig.PlanLogAsync()).Single().Blocks!);
        Assert.Equal(Utc(6, 18), block.StartUtc);
        Assert.Equal(Utc(6, 20), block.EndUtc);
    }

    [Fact]
    public async Task WhileTheNextDaysPricesAreNotOut_TheLogSaysItIsWaiting()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(CheapTonight, null);
        await rig.SaveGoalAsync(runHours: 2);

        await rig.Get<PlannerService>().PlanDueAsync();

        var entry = Assert.Single(await rig.PlanLogAsync());
        Assert.Contains(new LogDetail("Prices", "waiting for prices"), entry.Details!);
        Assert.Empty(entry.Blocks!);
    }

    [Fact]
    public async Task WithNoPricesAndLittleTimeLeft_TheLogSaysNoPricesYet()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(null, null);

        // Two hours of run before 13:00, with the clock at 11:00 local, is inside the time it takes to wait for prices.
        await rig.SaveGoalAsync(runHours: 2, readyBy: ["13:00"]);

        await rig.Get<PlannerService>().PlanDueAsync();

        var entry = Assert.Single(await rig.PlanLogAsync());
        Assert.Contains(new LogDetail("Prices", "no prices yet"), entry.Details!);
        Assert.Single(entry.Blocks!);
    }
}
