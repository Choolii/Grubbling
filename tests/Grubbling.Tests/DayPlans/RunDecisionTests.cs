using Grubbling.DayPlans;
using Grubbling.Rules;
using Xunit;

namespace Grubbling.Tests.DayPlans;

// What happens to a sauna's heat pump that may run 45 minutes at a time, or 120 in a cheap stretch.
public sealed class RunDecisionTests
{
    static readonly DateTimeOffset Now = new(2026, 11, 6, 13, 0, 0, TimeSpan.Zero);

    const string Warm = "Bastu is 22.4 °C, over 22 °C.";

    [Fact]
    public void APlannedRun_Starts()
    {
        Assert.Equal(RunOutcome.Start, Decide(step: Step()));
    }

    [Fact]
    public void NoRunPlanned_AndWarmEnough_DoesNothing()
    {
        Assert.Equal(RunOutcome.Nothing, Decide());
    }

    [Fact]
    public void UnderTheFloor_WithNoRunPlanned_StartsASafetyRun()
    {
        Assert.Equal(RunOutcome.StartSafety, Decide(floorProblem: "Bastu is 15.4 °C, under 16 °C."));
    }

    [Fact]
    public void UnderTheFloor_ButAlreadyOn_IsLeftAlone()
    {
        Assert.Equal(RunOutcome.Nothing, Decide(floorProblem: "Bastu is 15.4 °C, under 16 °C.", isOn: true));
    }

    [Fact]
    public void ARunningRun_EndsWhenItsStepIsOver()
    {
        Assert.Equal(RunOutcome.Stop, Decide(record: On(minutesAgo: 30)));
    }

    [Fact]
    public void ARunningRun_KeepsGoingInsideItsStep()
    {
        Assert.Equal(RunOutcome.Nothing, Decide(step: Step(), record: On(minutesAgo: 30)));
    }

    // A plan can never make a run longer than allowed, even one that still covers now.
    [Fact]
    public void ARun_EndsAtItsLimit_EvenInsideAStep()
    {
        Assert.Equal(RunOutcome.Stop, Decide(step: Step(), record: On(minutesAgo: 45)));
    }

    [Fact]
    public void ACheapRun_MayGoOnPastTheNormalLimit()
    {
        Assert.Equal(RunOutcome.Nothing, Decide(step: Step(), record: On(minutesAgo: 90, cheap: true)));
        Assert.Equal(RunOutcome.Stop, Decide(step: Step(), record: On(minutesAgo: 120, cheap: true)));
    }

    [Fact]
    public void ASafetyRun_EndsAtTheNormalLimit_NotWithAStep()
    {
        Assert.Equal(RunOutcome.Nothing, Decide(record: On(minutesAgo: 30, safety: true)));
        Assert.Equal(RunOutcome.Stop, Decide(record: On(minutesAgo: 45, safety: true)));
    }

    [Fact]
    public void AfterARun_TheRestIsKept_BeforeTheNextStarts()
    {
        Assert.Equal(RunOutcome.Nothing, Decide(step: Step(), record: Off(minutesAgo: 10)));
        Assert.Equal(RunOutcome.Start, Decide(step: Step(), record: Off(minutesAgo: 15)));
    }

    // The sensors are the thermostat: a device whose own thermostat does not work would heat on to its limit.
    [Fact]
    public void ARun_EndsOverTheCeiling_EvenInsideAStep()
    {
        Assert.Equal(RunOutcome.Stop, Decide(step: Step(), record: On(minutesAgo: 5), ceilingProblem: Warm));
        Assert.Equal(RunOutcome.Stop, Decide(record: On(minutesAgo: 5, safety: true), ceilingProblem: Warm));
    }

    [Fact]
    public void APlannedRun_DoesNotStart_OverTheCeiling()
    {
        Assert.Equal(RunOutcome.Nothing, Decide(step: Step(), ceilingProblem: Warm));
    }

    // The device's own thermostat does not work, so a heat pump someone else switched on heats on until it is switched off.
    [Fact]
    public void ADeviceOnOutsideARun_IsSwitchedOff_OverTheCeiling()
    {
        Assert.Equal(RunOutcome.SwitchOffWarm, Decide(isOn: true, ceilingProblem: Warm));
        Assert.Equal(RunOutcome.SwitchOffWarm, Decide(record: Off(minutesAgo: 5), isOn: true, ceilingProblem: Warm));
        Assert.Equal(RunOutcome.Nothing, Decide(isOn: true));
    }

    // A person who switched it on by hand has it while the override lasts, warm or not.
    [Fact]
    public void ADeviceSwitchedOnByHand_IsLeftOn_WhileTheOverrideLasts()
    {
        Assert.Equal(RunOutcome.Nothing, Decide(isOn: true, ceilingProblem: Warm, overridden: true));
    }

    [Fact]
    public void APausedInstruction_EndsItsRun()
    {
        Assert.Equal(RunOutcome.Stop, DecidePaused(On(minutesAgo: 5)));
    }

    [Fact]
    public void AManualChange_DuringARun_HandsTheDeviceOver()
    {
        Assert.Equal(RunOutcome.HandOver, Decide(step: Step(), record: On(minutesAgo: 5), overridden: true));
        Assert.Equal(RunOutcome.Nothing, Decide(step: Step(), overridden: true));
    }

    static RunOutcome Decide(
        DayPlanStep? step = null,
        RunRecord? record = null,
        bool overridden = false,
        bool isOn = false,
        string? floorProblem = null,
        string? ceilingProblem = null)
    {
        var situation = new RunSituation("climate.bastu_ac", Sauna(), step, record, overridden, isOn, floorProblem, Now, ceilingProblem);
        return RunDecision.Decide(situation);
    }

    // A paused or deleted instruction has no adjustment any more.
    static RunOutcome DecidePaused(RunRecord record)
    {
        var situation = new RunSituation("climate.bastu_ac", null, null, record, false, true, null, Now);
        return RunDecision.Decide(situation);
    }

    static Adjustment Sauna()
    {
        return new Adjustment
        {
            EntityId = "climate.bastu_ac",
            MinValue = 16m,
            MaxValue = 22m,
            GuardSensorIds = ["sensor.bastu"],
            GuardBelow = 16m,
            Intent = "Keep the cabin dry.",
            Runs = new AdjustmentRuns { OnMode = "heat", MaxMinutes = 45, CheapMaxMinutes = 120 }
        };
    }

    static DayPlanStep Step()
    {
        return new DayPlanStep("sauna", "climate.bastu_ac", Now.AddMinutes(-30), Now.AddMinutes(60), 20m, "Cheapest hours");
    }

    static RunRecord On(int minutesAgo, bool cheap = false, bool safety = false)
    {
        return new RunRecord { InstructionId = "sauna", EntityId = "climate.bastu_ac", IsOn = true, SinceUtc = Now.AddMinutes(-minutesAgo), Cheap = cheap, IsSafety = safety };
    }

    static RunRecord Off(int minutesAgo)
    {
        return new RunRecord { InstructionId = "sauna", EntityId = "climate.bastu_ac", IsOn = false, SinceUtc = Now.AddMinutes(-minutesAgo) };
    }
}
