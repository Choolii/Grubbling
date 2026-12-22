using Grubbling.Planner;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Planner;

public sealed class PlanDueTests
{
    static readonly DateTimeOffset NowUtc = PlannerRig.NowUtc;

    [Fact]
    public void AGoalThatWasNeverPlanned_IsDue()
    {
        Assert.True(PlanDue.Decide(null, null, "key", Facts()));
    }

    [Fact]
    public void AGoalWithTheSameKey_IsNotDue()
    {
        Assert.False(PlanDue.Decide(Plan(), "key", "key", Facts()));
    }

    [Fact]
    public void AGoalWithANewKey_IsDue()
    {
        Assert.True(PlanDue.Decide(Plan(), "old", "new", Facts()));
    }

    [Fact]
    public void ADeviceOnWithNoTurnOff_IsDueEvenWithTheSameKey()
    {
        Assert.True(PlanDue.Decide(Plan(), "key", "key", Facts(turnOffMissing: true)));
    }

    [Fact]
    public void AWaitThatIsOver_IsDue()
    {
        var previous = Plan(retryAt: NowUtc.AddMinutes(-1));

        Assert.True(PlanDue.Decide(previous, "key", "key", Facts()));
    }

    [Fact]
    public void AWaitThatIsNotOverYet_IsNotDue()
    {
        var previous = Plan(retryAt: NowUtc.AddMinutes(5));

        Assert.False(PlanDue.Decide(previous, "key", "key", Facts()));
    }

    [Fact]
    public void PricesThatVanish_KeepAPlanThatWasMadeWithPrices()
    {
        Assert.False(PlanDue.Decide(Plan(hadPrices: true), "old", "new", Facts(pricesLost: true)));
    }

    [Fact]
    public void PricesThatVanish_StillPlanAGoalThatWasMadeWithoutPrices()
    {
        Assert.True(PlanDue.Decide(Plan(hadPrices: false), "old", "new", Facts(pricesLost: true)));
    }

    [Fact]
    public void PricesThatVanish_DoNotStopAWaitThatIsOver()
    {
        var previous = Plan(hadPrices: true, retryAt: NowUtc.AddMinutes(-1));

        Assert.True(PlanDue.Decide(previous, "old", "new", Facts(pricesLost: true)));
    }

    static PlanFacts Facts(bool pricesLost = false, bool turnOffMissing = false)
    {
        return new PlanFacts(pricesLost, turnOffMissing, NowUtc);
    }

    static GoalPlan Plan(bool hadPrices = true, DateTimeOffset? retryAt = null)
    {
        return new GoalPlan
        {
            InstructionId = "inst0001",
            PlannedAtUtc = NowUtc,
            HadPrices = hadPrices,
            RetryAtUtc = retryAt
        };
    }
}
