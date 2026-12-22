using Grubbling.DayPlans;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.DayPlans;

// Every row of the decision table, on its own. A device is planned to go down from 21 to 18 with its guard fine, and
// each test names only what differs from that.
public sealed class AdjustmentDecisionTests
{
    const string HeatPump = "climate.heat_pump";
    const string GuardProblem = "Living room is 18.5 °C, under 19 °C.";
    const string RaiseProblem = "Living room is 23.5 °C, over 23 °C.";

    static readonly DayPlanStep Lowering = new(
        "abc12345", HeatPump, PlannerRig.Utc(6, 11), PlannerRig.Utc(6, 12), 18m, "Most expensive stretch of the day");

    [Fact]
    public void NoStepCoversNow_AndNothingWasChanged_NothingIsDone()
    {
        Assert.Equal(AdjustmentOutcome.Nothing, AdjustmentDecision.Decide(Situation(noStep: true)));
    }

    [Fact]
    public void AStepCoversNow_AndNothingWasChanged_ItIsApplied()
    {
        Assert.Equal(AdjustmentOutcome.Apply, AdjustmentDecision.Decide(Situation()));
    }

    [Fact]
    public void ALowering_WhileTheGuardIsBreached_IsSkipped()
    {
        Assert.Equal(AdjustmentOutcome.SkipGuard, AdjustmentDecision.Decide(Situation(guardProblem: GuardProblem)));
    }

    [Fact]
    public void TheGuard_OnlyStopsALowering_ARaiseIsStillApplied()
    {
        var raise = Lowering with { Value = 22m };

        Assert.Equal(AdjustmentOutcome.Apply, AdjustmentDecision.Decide(Situation(step: raise, guardProblem: GuardProblem)));
    }

    [Fact]
    public void ARaise_WhileASensorIsOverTheUpperLimit_IsSkipped()
    {
        var raise = Lowering with { Value = 22m };

        Assert.Equal(AdjustmentOutcome.SkipGuard, AdjustmentDecision.Decide(Situation(step: raise, raiseProblem: RaiseProblem)));
    }

    [Fact]
    public void ARaiseThatIsRunning_WhenASensorGoesOverTheUpperLimit_IsRestoredEarly()
    {
        var raise = Lowering with { Value = 22m };
        var situation = Situation(step: raise, record: Changed(22m, 21m), raiseProblem: RaiseProblem);

        Assert.Equal(AdjustmentOutcome.RestoreEarly, AdjustmentDecision.Decide(situation));
        Assert.Equal(RaiseProblem, AdjustmentDecision.StopReasonOf(situation, raise.Value));
    }

    [Fact]
    public void TheUpperLimit_OnlyStopsARaise_ALoweringIsStillApplied()
    {
        Assert.Equal(AdjustmentOutcome.Apply, AdjustmentDecision.Decide(Situation(raiseProblem: RaiseProblem)));
    }

    [Fact]
    public void WhenThePersonHasTheDevice_ACoveringStepIsLeftAlone()
    {
        Assert.Equal(AdjustmentOutcome.Leave, AdjustmentDecision.Decide(Situation(overridden: true)));
    }

    [Fact]
    public void TheSameStepAlreadyLowered_IsLeftAlone()
    {
        Assert.Equal(AdjustmentOutcome.Nothing, AdjustmentDecision.Decide(Situation(record: Changed(18m, 21m))));
    }

    [Fact]
    public void TheSameStepAlreadyLowered_WhenTheGuardIsBreached_IsRestoredEarly()
    {
        var situation = Situation(record: Changed(18m, 21m), guardProblem: GuardProblem);

        Assert.Equal(AdjustmentOutcome.RestoreEarly, AdjustmentDecision.Decide(situation));
    }

    [Fact]
    public void TheSameStep_AfterItEndedEarly_IsNotSetAgain()
    {
        var ended = new AdjustmentRecord
        {
            InstructionId = Lowering.InstructionId,
            EntityId = HeatPump,
            StepStartUtc = Lowering.StartUtc,
            StepEndUtc = Lowering.EndUtc,
            EndedEarly = true,
            Note = GuardProblem
        };

        Assert.Equal(AdjustmentOutcome.Nothing, AdjustmentDecision.Decide(Situation(record: ended)));
        Assert.Equal(AdjustmentOutcome.Forget, AdjustmentDecision.Decide(Situation(noStep: true, record: ended)));
    }

    [Fact]
    public void ABackToBackStep_IsAppliedWithoutGoingBackToTheNormalSettingInBetween()
    {
        // The earlier step ended at 11:00, so this one is another step. Its normal is the one kept, not the 17 the device has now.
        var earlier = Changed(17m, 21m) with { StepEndUtc = PlannerRig.Utc(6, 11) };
        var situation = Situation(record: earlier, currentTarget: 17m);

        Assert.Equal(AdjustmentOutcome.Apply, AdjustmentDecision.Decide(situation));
        Assert.Equal(21m, situation.Normal);
    }

    [Fact]
    public void ABackToBackLowering_WhenTheGuardIsBreached_IsRestoredEarly()
    {
        var earlier = Changed(17m, 21m) with { StepEndUtc = PlannerRig.Utc(6, 11) };

        Assert.Equal(AdjustmentOutcome.RestoreEarly, AdjustmentDecision.Decide(Situation(record: earlier, guardProblem: GuardProblem)));
    }

    [Fact]
    public void TheSameStepAtAnotherValue_IsSetAgain()
    {
        Assert.Equal(AdjustmentOutcome.Apply, AdjustmentDecision.Decide(Situation(record: Changed(17m, 21m))));
    }

    [Fact]
    public void AChangeWhoseStepIsOver_IsRestored()
    {
        Assert.Equal(AdjustmentOutcome.Restore, AdjustmentDecision.Decide(Situation(noStep: true, record: Changed(18m, 21m))));
    }

    [Fact]
    public void AChangeWhoseStepIsOver_ButChangedByHand_IsDroppedNotRestored()
    {
        var situation = Situation(noStep: true, record: Changed(18m, 21m), overridden: true);

        Assert.Equal(AdjustmentOutcome.DropByHand, AdjustmentDecision.Decide(situation));
    }

    [Fact]
    public void APausedInstruction_WithAChange_IsRestored()
    {
        var situation = Situation(noStep: true, record: Changed(18m, 21m), paused: true);

        Assert.Equal(AdjustmentOutcome.Restore, AdjustmentDecision.Decide(situation));
    }

    [Fact]
    public void ASkippedStep_WhenTheGuardRecovers_IsAppliedAfterAll()
    {
        Assert.Equal(AdjustmentOutcome.Apply, AdjustmentDecision.Decide(Situation(record: Skipped())));
    }

    [Fact]
    public void ASkippedStep_WhileTheGuardIsStillBreached_IsNotLoggedAgain()
    {
        Assert.Equal(AdjustmentOutcome.Nothing, AdjustmentDecision.Decide(Situation(record: Skipped(), guardProblem: GuardProblem)));
    }

    [Fact]
    public void AFailedCall_AfterItsStepIsOver_IsRestoredInCaseItReachedTheDevice()
    {
        var failed = Record() with { ReturnValue = 21m };

        Assert.Equal(AdjustmentOutcome.Restore, AdjustmentDecision.Decide(Situation(noStep: true, record: failed)));
    }

    [Fact]
    public void ASkipRecord_AfterItsStepIsOver_IsForgottenWithoutACall()
    {
        Assert.Equal(AdjustmentOutcome.Forget, AdjustmentDecision.Decide(Situation(noStep: true, record: Skipped())));
    }

    [Fact]
    public void WithNoSettingToPutBack_TheStepIsSkipped()
    {
        var situation = Situation(currentTarget: null, adjustment: Plan(normalValue: null));

        Assert.Equal(AdjustmentOutcome.SkipNoSetting, AdjustmentDecision.Decide(situation));
    }

    [Fact]
    public void WithNoSettingToPutBack_TheSkipIsLoggedOnce()
    {
        var situation = Situation(currentTarget: null, adjustment: Plan(normalValue: null), record: Skipped());

        Assert.Equal(AdjustmentOutcome.Nothing, AdjustmentDecision.Decide(situation));
    }

    [Fact]
    public void TheNormalSetting_IsTheAdjustmentsNormalValue_WhenItHasOne()
    {
        var situation = Situation(currentTarget: 22m, adjustment: Plan(normalValue: 20m));

        Assert.Equal(20m, situation.Normal);
    }

    // A device that is planned to go down from 21 to 18, with its guard fine and nothing changed yet. noStep means no
    // step covers now. paused means the instruction is no longer an active adjustment.
    static AdjustmentSituation Situation(
        bool noStep = false,
        DayPlanStep? step = null,
        AdjustmentRecord? record = null,
        bool overridden = false,
        decimal? currentTarget = 21m,
        string? guardProblem = null,
        string? raiseProblem = null,
        Adjustment? adjustment = null,
        bool paused = false)
    {
        return new AdjustmentSituation(
            EntityId: HeatPump,
            Adjustment: paused ? null : adjustment ?? Plan(normalValue: null),
            Step: noStep ? null : step ?? Lowering,
            Record: record,
            Overridden: overridden,
            CurrentTarget: currentTarget,
            StopReason: guardProblem,
            RaiseStopReason: raiseProblem);
    }

    static Adjustment Plan(decimal? normalValue)
    {
        return new Adjustment
        {
            EntityId = HeatPump,
            MinValue = 17,
            MaxValue = 21,
            NormalValue = normalValue,
            GuardSensorIds = ["sensor.vardagsrum"],
            GuardBelow = 19m
        };
    }

    // A change in place: 18 set, 21 to go back to, for the step that ends at 12:00.
    static AdjustmentRecord Changed(decimal applied, decimal returnValue)
    {
        return Record() with { AppliedValue = applied, ReturnValue = returnValue };
    }

    // A step that was skipped because the guard was breached. Nothing was changed.
    static AdjustmentRecord Skipped()
    {
        return Record() with { Note = GuardProblem };
    }

    static AdjustmentRecord Record()
    {
        return new AdjustmentRecord
        {
            InstructionId = Lowering.InstructionId,
            EntityId = HeatPump,
            StepStartUtc = Lowering.StartUtc,
            StepEndUtc = Lowering.EndUtc
        };
    }
}
