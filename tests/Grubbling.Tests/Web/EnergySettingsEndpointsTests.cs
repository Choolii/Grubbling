using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Grubbling.HomeModel;
using Grubbling.Planner;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Web;

public sealed class EnergySettingsEndpointsTests
{
    [Fact]
    public async Task TheFees_ShowInThePrices_AndMoveThePlanToTheCheapestTotal()
    {
        await using var rig = new PlannerRig();
        using var client = rig.App.CreateClient();

        // By the sensor alone 13:00 local is cheapest. With the daytime fee, 23:00 is.
        await rig.UsePricesAsync(PlannerRig.Day(0.90m, (13, 0.40m), (23, 0.50m)), PlannerRig.Day(0.90m));
        var goal = await rig.SaveGoalAsync(runHours: 1);
        var before = await PlanStartAsync(rig, goal.Id);

        var saved = await client.PutAsJsonAsync("/api/home/energy", new { vatPercent = 0, feePerKwh = 0.10, dayFeePerKwh = 0.40, dayFeeFrom = "06:00", dayFeeTo = "22:00" });
        var after = await PlanStartAsync(rig, goal.Id);
        var prices = await client.GetFromJsonAsync<JsonElement>("/api/prices");

        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        Assert.Equal(PlannerRig.Utc(6, 12), before);
        Assert.Equal(PlannerRig.Utc(6, 22), after);
        Assert.Equal(1.00m, prices.GetProperty("slots")[0].GetProperty("price").GetDecimal());
    }

    [Theory]
    [InlineData(-1, 0, "06:00", "22:00")]
    [InlineData(25, -1, "06:00", "22:00")]
    [InlineData(25, 1, "22:00", "06:00")]
    [InlineData(25, 1, "6", "22:00")]
    public async Task OddValues_AreRefused_AndNothingIsSaved(decimal vat, decimal dayFee, string from, string to)
    {
        await using var rig = new PlannerRig();
        using var client = rig.App.CreateClient();

        var answer = await client.PutAsJsonAsync("/api/home/energy", new { vatPercent = vat, dayFeePerKwh = dayFee, dayFeeFrom = from, dayFeeTo = to });

        Assert.Equal(HttpStatusCode.BadRequest, answer.StatusCode);
        Assert.Equal(new EnergySettings(), (await rig.Get<HomeStore>().LoadAsync()).Energy);
    }

    static async Task<DateTimeOffset> PlanStartAsync(PlannerRig rig, string goalId)
    {
        await rig.Get<PlannerService>().PlanDueAsync();
        return rig.Get<PlannerStatus>().Get(goalId)!.Blocks[0].StartUtc;
    }
}
