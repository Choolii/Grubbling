using Grubbling.DayPlans;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.DayPlans;

// Each rule of the decision for a quota switch. The step is 12:00–13:00 local, which is 11:00–12:00 UTC. The quota is
// running: not reached, and not short of time.
public sealed class QuotaDecisionTests
{
    static readonly DayPlanStep Step = new("quota1", "switch.charger", PlannerRig.Utc(6, 11), PlannerRig.Utc(6, 12), 0m, "Cheap hours", TurnsOn: true);

    static readonly QuotaStatus Running = StatusOf(reached: false, mustRunNow: false);

    [Fact]
    public void AStepCoversNow_TheSwitchIsTurnedOn()
    {
        Assert.Equal(QuotaOutcome.TurnOn, Decide(step: Step));
    }

    [Fact]
    public void NoStepAndNoNeed_NothingIsDone()
    {
        Assert.Equal(QuotaOutcome.Nothing, Decide());
    }

    [Fact]
    public void ThePeriodWouldEndShort_TheSwitchIsTurnedOnWithoutAStep()
    {
        Assert.Equal(QuotaOutcome.TurnOn, Decide(status: StatusOf(reached: false, mustRunNow: true)));
    }

    [Fact]
    public void TheAmountIsDone_TheSwitchIsNotTurnedOn()
    {
        Assert.Equal(QuotaOutcome.Nothing, Decide(step: Step, status: StatusOf(reached: true, mustRunNow: true)));
    }

    [Fact]
    public void AStepCoversNow_ButTheInstructionIsPaused_NothingIsDone()
    {
        Assert.Equal(QuotaOutcome.Nothing, Decide(step: Step, active: false));
    }

    [Fact]
    public void ASwitchGrubblingTurnedOn_StaysOn_DuringItsStep()
    {
        Assert.Equal(QuotaOutcome.Nothing, Decide(step: Step, record: OnRecord(), isOn: true));
    }

    [Fact]
    public void ASwitchGrubblingTurnedOn_StaysOn_WhenThePeriodWouldEndShort()
    {
        Assert.Equal(QuotaOutcome.Nothing, Decide(status: StatusOf(reached: false, mustRunNow: true), record: OnRecord(), isOn: true));
    }

    [Fact]
    public void TheStepIsOver_TheSwitchIsTurnedOff()
    {
        Assert.Equal(QuotaOutcome.TurnOff, Decide(record: OnRecord(), isOn: true));
    }

    [Fact]
    public void TheAmountIsDone_TheSwitchIsTurnedOff_EvenDuringTheStep()
    {
        Assert.Equal(QuotaOutcome.TurnOff, Decide(step: Step, status: StatusOf(reached: true, mustRunNow: false), record: OnRecord(), isOn: true));
    }

    [Fact]
    public void ThePausedInstruction_TurnsTheSwitchOff()
    {
        Assert.Equal(QuotaOutcome.TurnOff, Decide(step: Step, record: OnRecord(), isOn: true, active: false));
    }

    [Fact]
    public void AChangeByHand_WhileGrubblingHadItOn_HandsTheSwitchOver()
    {
        Assert.Equal(QuotaOutcome.HandOver, Decide(step: Step, record: OnRecord(), overridden: true));
    }

    [Fact]
    public void AChangeByHand_WithNoRecord_NothingIsDone()
    {
        Assert.Equal(QuotaOutcome.Nothing, Decide(step: Step, overridden: true));
    }

    [Fact]
    public void AStepTurnedOnOnce_IsNotTurnedOnAgain_AfterAPersonTurnedItOff()
    {
        var record = new QuotaRecord { InstructionId = "quota1", EntityId = "switch.charger", StepStartUtc = Step.StartUtc };

        Assert.Equal(QuotaOutcome.Nothing, Decide(step: Step, record: record));
    }

    [Fact]
    public void AStepTurnedOnOnce_IsTurnedOnAgain_WhenThePeriodWouldEndShort()
    {
        var record = new QuotaRecord { InstructionId = "quota1", EntityId = "switch.charger", StepStartUtc = Step.StartUtc };

        Assert.Equal(QuotaOutcome.TurnOn, Decide(step: Step, status: StatusOf(reached: false, mustRunNow: true), record: record));
    }

    [Fact]
    public void ASwitchAPersonTurnedOn_IsLeftAlone()
    {
        Assert.Equal(QuotaOutcome.Nothing, Decide(step: Step, isOn: true));
    }

    static QuotaOutcome Decide(
        DayPlanStep? step = null,
        QuotaStatus? status = null,
        QuotaRecord? record = null,
        bool active = true,
        bool overridden = false,
        bool isOn = false)
    {
        return QuotaDecision.Decide(new QuotaSituation(active, step, status ?? Running, record, overridden, isOn));
    }

    static QuotaRecord OnRecord()
    {
        return new QuotaRecord { InstructionId = "quota1", EntityId = "switch.charger", IsOn = true, StepStartUtc = Step.StartUtc };
    }

    // A period of a week with 10 kWh still to do, and 5 hours of it left.
    static QuotaStatus StatusOf(bool reached, bool mustRunNow)
    {
        var period = new QuotaPeriod(PlannerRig.Utc(2, 0), PlannerRig.Utc(9, 0));
        return new QuotaStatus(period, 0m, 10m, 10m, 5m, reached, mustRunNow);
    }
}
