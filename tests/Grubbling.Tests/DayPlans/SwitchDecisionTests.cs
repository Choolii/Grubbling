using Grubbling.DayPlans;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.DayPlans;

// Each row of the decision for a switch that is on when it is expensive. The step is 12:00–13:00 UTC.
public sealed class SwitchDecisionTests
{
    static readonly DayPlanStep Step = new("mode1", "input_boolean.mode", PlannerRig.Utc(6, 12), PlannerRig.Utc(6, 13), 0m, "Price peak", TurnsOn: true);

    static readonly SwitchRecord OnRecord = new() { InstructionId = "mode1", EntityId = "input_boolean.mode", IsOn = true, StepStartUtc = Step.StartUtc };

    [Fact]
    public void AStepCoversNow_TheSwitchIsTurnedOn()
    {
        Assert.Equal(SwitchOutcome.TurnOn, Decide(step: Step, record: null));
    }

    [Fact]
    public void ASwitchGrubblingTurnedOn_StaysOn_DuringItsStep()
    {
        Assert.Equal(SwitchOutcome.Nothing, Decide(step: Step, record: OnRecord, isOn: true));
    }

    [Fact]
    public void TheStepIsOver_TheSwitchIsTurnedOff()
    {
        Assert.Equal(SwitchOutcome.TurnOff, Decide(step: null, record: OnRecord, isOn: true));
    }

    [Fact]
    public void ThePausedInstruction_TurnsTheSwitchOff()
    {
        Assert.Equal(SwitchOutcome.TurnOff, Decide(step: Step, record: OnRecord, isOn: true, active: false));
    }

    [Fact]
    public void ASwitchAPersonTurnedOn_IsLeftAlone()
    {
        Assert.Equal(SwitchOutcome.Nothing, Decide(step: Step, record: null, isOn: true));
        Assert.Equal(SwitchOutcome.Nothing, Decide(step: null, record: null, isOn: true));
    }

    [Fact]
    public void AChangeByHand_HandsTheSwitchOver()
    {
        Assert.Equal(SwitchOutcome.HandOver, Decide(step: Step, record: OnRecord, overridden: true));
    }

    // The person turned it off during the step, so it stays off until the next step.
    [Fact]
    public void AStepThatWasHandedOver_IsNotTurnedOnAgain()
    {
        var handedOver = OnRecord with { IsOn = false };

        Assert.Equal(SwitchOutcome.Nothing, Decide(step: Step, record: handedOver));
    }

    [Fact]
    public void TheNextStep_TurnsTheSwitchOnAgain()
    {
        var earlier = OnRecord with { IsOn = false, StepStartUtc = PlannerRig.Utc(6, 8) };

        Assert.Equal(SwitchOutcome.TurnOn, Decide(step: Step, record: earlier));
    }

    static SwitchOutcome Decide(DayPlanStep? step, SwitchRecord? record, bool isOn = false, bool active = true, bool overridden = false)
    {
        return SwitchDecision.Decide(new SwitchSituation(active, step, record, overridden, isOn));
    }
}
