using System.Net;
using System.Text.Json;
using Grubbling.DayPlans;
using Grubbling.Executor;
using Grubbling.Rules;
using Grubbling.Settings;
using Grubbling.Tests.Fakes;
using Xunit;
using static Grubbling.Tests.Fakes.PlannerRig;

namespace Grubbling.Tests.DayPlans;

// A heat pump's offset that may go up one degree every 20 minutes, so its immersion heater stays off. Normal is 0. The
// plan is made well, and then something gets in its way.
public sealed class SlowRaiseTests
{
    const string Offset = "number.offset";
    const string GuardRoute = "/api/states/sensor.vardagsrum";

    static readonly AdjustmentRaise OneIn20 = new() { Step = 1, EveryMinutes = 20 };

    [Theory]
    [InlineData(4, 0, null, 1)] // A jump becomes one step.
    [InlineData(4, 3, 20.0, 4)]
    [InlineData(4, 3, 10.0, 3)] // Too soon.
    [InlineData(4, 3, 19.5, 4)] // The passes are not exactly on time.
    [InlineData(-3, 5, 1.0, -3)] // Down is never slowed.
    public void TheRaise_IsHeldToItsPace(double target, double level, double? raisedMinutesAgo, double expected)
    {
        DateTimeOffset? raisedUtc = raisedMinutesAgo is { } minutes ? NowUtc.AddMinutes(-minutes) : null;

        Assert.Equal((decimal)expected, RaisePace.Next((decimal)target, (decimal)level, OneIn20, raisedUtc, NowUtc));
    }

    [Fact]
    public void WhatIsNeededNow_ComesBeforeThePace_ButNoMore()
    {
        Assert.Equal(45m, RaisePace.Next(60, 35, OneIn20, null, NowUtc, needed: 45));
        Assert.Equal(60m, RaisePace.Next(60, 35, raise: null, null, NowUtc));
    }

    // The living room thermometer was away too long at step 3, so the offset went back to 0. The next step is 4.
    [Fact]
    public async Task AfterAnInterruptedRaise_TheNextStepClimbs_InsteadOfJumping()
    {
        await using var rig = await RigAsync((Utc(6, 11), 3), (Utc(6, 11, 20), 4), (Utc(6, 11, 40), 5));
        await rig.Get<AdjustmentStateStore>().PutAsync(new AdjustmentRecord
        {
            InstructionId = "a", EntityId = Offset, StepStartUtc = Utc(6, 11), StepEndUtc = Utc(6, 11, 20),
            AppliedValue = 3, ReturnValue = 0, RaisedUtc = Utc(6, 11)
        });
        SetGuard(rig, "unavailable", Utc(6, 10));

        await RunAsync(rig, Utc(6, 11, 14));
        SetGuard(rig, "22", Utc(6, 11, 15));
        await RunAsync(rig, Utc(6, 11, 20));
        await RunAsync(rig, Utc(6, 11, 21));
        await RunAsync(rig, Utc(6, 11, 40));

        Assert.Equal([0m, 1m, 2m], Values(rig));
    }

    [Fact]
    public async Task ALongStep_IsReached_OneStepAtATime()
    {
        await using var rig = await RigAsync((Utc(6, 11), 3));

        for (var minute = 0; minute < 60; minute += 5)
        {
            await RunAsync(rig, Utc(6, 11, minute));
        }

        Assert.Equal([1m, 2m, 3m], Values(rig));
    }

    [Fact]
    public async Task AfterALowering_TheSettingGoesBackSlowly_AndIsCheckedOnce()
    {
        await using var rig = await RigAsync((Utc(6, 11), -3));
        await RunAsync(rig, Utc(6, 11));

        for (var minute = 0; minute < 60; minute += 10)
        {
            await RunAsync(rig, Utc(6, 12, minute));
        }

        Assert.Equal([-3m, -2m, -1m, 0m], Values(rig));
        Assert.Empty(await rig.Get<AdjustmentStateStore>().ListAsync());
        Assert.Equal(-3m, Assert.Single(await rig.Get<AdjustmentCheckStore>().LoadAllAsync()).AppliedValue);
    }

    [Fact]
    public async Task AHouseThatIsTooCold_IsNotMadeToWait()
    {
        await using var rig = await RigAsync((Utc(6, 11), -3));
        await RunAsync(rig, Utc(6, 11));
        SetGuard(rig, "19", Utc(6, 11, 5));

        await RunAsync(rig, Utc(6, 11, 6));

        Assert.Equal([-3m, 0m], Values(rig));
    }

    [Theory]
    [InlineData(14, 1)] // Only just away, so the raise goes on.
    [InlineData(15, 2)] // Away too long, so it is ended.
    public async Task AGuardThatDropsOut_EndsTheRaise_OnlyAfterAWhile(int minutesAway, int calls)
    {
        await using var rig = await RigAsync((Utc(6, 11), 1));
        await RunAsync(rig, Utc(6, 11));
        SetGuard(rig, "unavailable", Utc(6, 11, 5));

        await RunAsync(rig, Utc(6, 11, 5 + minutesAway));

        Assert.Equal(calls, Values(rig).Count);
    }

    [Fact]
    public async Task AGuardThatJustDroppedOut_StillStopsANewChange()
    {
        await using var rig = await RigAsync((Utc(6, 11), 1));
        SetGuard(rig, "unavailable", Utc(6, 11));

        await RunAsync(rig, Utc(6, 11, 1));

        Assert.Empty(Values(rig));
    }

    // Each step lasts until the next one, and the last one until 12:00 UTC.
    static async Task<PlannerRig> RigAsync(params (DateTimeOffset StartUtc, decimal Value)[] steps)
    {
        var rig = new PlannerRig(changeSettings: settings => settings.DryRun = false);
        rig.Routes["/api/states/" + Offset] = new FakeRoute(HttpStatusCode.OK, """{"entity_id":"number.offset","state":"0","attributes":{"friendly_name":"Offset","min":-10,"max":10,"step":1,"unit_of_measurement":"°C"} }""");
        SetGuard(rig, "22", Utc(6, 9));
        await rig.Get<InstructionStore>().SaveAsync(new Instruction
        {
            Id = "a",
            Text = "Heat before it is expensive",
            Status = InstructionStatus.Active,
            Adjustment = new Adjustment
            {
                EntityId = Offset, MinValue = -3, MaxValue = 8, NormalValue = 0, Raise = OneIn20,
                GuardSensorIds = ["sensor.vardagsrum"], GuardBelow = 20, GuardAbove = 25
            }
        });

        var planned = steps
            .Select((step, index) => new DayPlanStep("a", Offset, step.StartUtc, index + 1 < steps.Length ? steps[index + 1].StartUtc : Utc(6, 12), step.Value, "Plan"))
            .ToList();
        await rig.Get<DayPlanStore>().SaveAsync(new DayPlan(new DateOnly(2026, 11, 6), NowUtc, "First plan", "Plan.", planned, [], [], true, null, "", ""));
        return rig;
    }

    static void SetGuard(PlannerRig rig, string state, DateTimeOffset changedUtc)
    {
        rig.Routes[GuardRoute] = new FakeRoute(HttpStatusCode.OK,
            $$"""{"entity_id":"sensor.vardagsrum","state":"{{state}}","last_changed":"{{changedUtc:O}}","attributes":{"friendly_name":"Living room"} }""");
    }

    static async Task RunAsync(PlannerRig rig, DateTimeOffset nowUtc)
    {
        rig.Time.Now = nowUtc;
        await rig.Get<AdjustmentRunner>().RunAsync(TimeZoneInfo.Utc, null, default);
    }

    // The offsets that were sent, in order.
    static List<decimal> Values(PlannerRig rig)
    {
        var handler = rig.App.HomeHandler;
        return handler.Calls
            .Zip(handler.Bodies)
            .Where(call => call.First == "POST /api/services/number/set_value")
            .Select(call => JsonDocument.Parse(call.Second!).RootElement.GetProperty("value").GetDecimal())
            .ToList();
    }
}
