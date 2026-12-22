using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Grubbling.DayPlans;
using Grubbling.HomeModel;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Web;

// The day plan over HTTP. Nothing is returned until a plan exists, and then the times are in the home's zone.
public sealed class DayPlanEndpointsTests
{
    [Fact]
    public async Task GetDayPlan_Is204_BeforeAnyPlanIsMade()
    {
        await using var rig = new PlannerRig();
        using var client = rig.App.CreateClient();

        var response = await client.GetAsync("/api/day-plan");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task GetDayPlan_ShowsEachStepWithItsLocalTimesAndDay()
    {
        await using var rig = new PlannerRig();
        await rig.Get<DayPlanStore>().SaveAsync(Plan());
        using var client = rig.App.CreateClient();

        var body = await client.GetFromJsonAsync<JsonElement>("/api/day-plan");

        Assert.Equal("2026-11-06", body.GetProperty("day").GetString());
        Assert.Equal("First plan", body.GetProperty("trigger").GetString());
        Assert.Equal("Expensive at noon.", body.GetProperty("outlook").GetString());
        Assert.True(body.GetProperty("fromAi").GetBoolean());
        var step = Assert.Single(body.GetProperty("steps").EnumerateArray());
        Assert.Equal("abc12345", step.GetProperty("instructionId").GetString());
        Assert.Equal("2026-11-06", step.GetProperty("date").GetString());
        Assert.Equal("12:00", step.GetProperty("start").GetString());
        Assert.Equal("13:00", step.GetProperty("end").GetString());
        Assert.Equal(18, step.GetProperty("value").GetDecimal());
    }

    // The card's line says what Grubbling does with the device now. A change in place is named with its end and its return.
    [Fact]
    public async Task GetDayPlan_SaysWhatTheAdjustmentIsDoingNow()
    {
        await using var rig = new PlannerRig();
        await rig.Get<DayPlanStore>().SaveAsync(Plan());
        await rig.Get<AdjustmentStateStore>().PutAsync(new AdjustmentRecord
        {
            InstructionId = "abc12345",
            EntityId = "climate.heat_pump",
            StepStartUtc = PlannerRig.Utc(6, 11),
            StepEndUtc = PlannerRig.Utc(6, 12),
            AppliedValue = 18m,
            ReturnValue = 21m
        });
        using var client = rig.App.CreateClient();

        var body = await client.GetFromJsonAsync<JsonElement>("/api/day-plan");

        var state = Assert.Single(body.GetProperty("adjustments").EnumerateArray());
        Assert.Equal("abc12345", state.GetProperty("instructionId").GetString());
        Assert.Equal("Now: lowered to 18 °C until 13:00, then back to 21 °C.", state.GetProperty("text").GetString());
    }

    // The Home tab reads the plan every 30 seconds, so the page must not ask Home Assistant for anything.
    [Fact]
    public async Task GetDayPlan_DoesNotAskHomeAssistant()
    {
        await using var rig = new PlannerRig(changeSettings: settings => settings.ExecutorEnabled = false);
        await rig.Get<HomeClock>().TryZoneAsync();
        await rig.Get<DayPlanStore>().SaveAsync(Plan());
        rig.App.HomeHandler.Calls.Clear();
        using var client = rig.App.CreateClient();

        await client.GetFromJsonAsync<JsonElement>("/api/day-plan");

        Assert.Empty(rig.App.HomeHandler.Calls);
    }

    static DayPlan Plan()
    {
        return new DayPlan(
            Day: new DateOnly(2026, 11, 6),
            MadeAtUtc: PlannerRig.NowUtc,
            Trigger: "First plan",
            Outlook: "Expensive at noon.",
            Steps:
            [
                new DayPlanStep("abc12345", "climate.heat_pump", PlannerRig.Utc(6, 11), PlannerRig.Utc(6, 12), 18m, "Dearest hour")
            ],
            Struck: [],
            Watch: [],
            FromAi: true,
            ModelName: "Test AI · test-model",
            PriceFingerprint: "prices",
            AdjustmentsKey: "abc12345:1");
    }
}
