using System.Net.Http.Json;
using System.Text.Json;
using Grubbling.Planner;
using Grubbling.Tests.Fakes;
using Xunit;
using static Grubbling.Tests.Fakes.PlannerRig;

namespace Grubbling.Tests.Web;

public sealed class GoalPlanEndpointsTests
{
    // Tonight 19:00 to 21:00 is cheap.
    static readonly decimal[] CheapTonight = Day(0.90m, (19, 0.10m), (20, 0.10m));

    [Fact]
    public async Task GetPlans_IsEmpty_BeforeAnythingIsPlanned()
    {
        await using var rig = new PlannerRig();
        using var client = rig.App.CreateClient();

        var body = await client.GetFromJsonAsync<JsonElement>("/api/goals/plans");

        Assert.Empty(body.EnumerateArray());
    }

    [Fact]
    public async Task GetPlans_ListsThePlanOfEachGoal()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(CheapTonight, Day(0.90m));
        var goal = await rig.SaveGoalAsync();
        await rig.Get<PlannerService>().PlanDueAsync();
        using var client = rig.App.CreateClient();

        var body = await client.GetFromJsonAsync<JsonElement>("/api/goals/plans");

        var plan = Assert.Single(body.EnumerateArray());
        Assert.Equal(goal.Id, plan.GetProperty("instructionId").GetString());
        Assert.StartsWith("Water heater: cheapest 2 h before Sat 06:30", plan.GetProperty("lines")[0].GetString()!);
    }
}
