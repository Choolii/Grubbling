using Grubbling.Executor;
using Grubbling.DayPlans;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.DayPlans;

// When a day plan is due, and why. The planner passes every minute, so the hold keeps the AI from being asked on each one.
public sealed class DayPlanDueTests
{
    // 11:00 local on Friday 6 November.
    static readonly DateTimeOffset NowUtc = PlannerRig.NowUtc;

    static readonly DateOnly Today = new(2026, 11, 6);

    [Fact]
    public void WithNoPlanYet_TheFirstPlanIsDue()
    {
        Assert.Equal("First plan", DayPlanDue.Reason(null, Facts()));
    }

    [Fact]
    public void WhenTheDayChanged_ANewDayIsDue()
    {
        var last = Plan(day: Today.AddDays(-1));

        Assert.Equal("New day", DayPlanDue.Reason(last, Facts()));
    }

    [Fact]
    public void WhenThePricesChanged_NewPricesAreDue()
    {
        var last = Plan(priceFingerprint: "old");

        Assert.Equal("New prices", DayPlanDue.Reason(last, Facts()));
    }

    [Fact]
    public void WhenTheAdjustmentsChanged_AnAdjustmentChangedIsDue()
    {
        var last = Plan(adjustmentsKey: "abc12345:1");

        Assert.Equal("An adjustment changed", DayPlanDue.Reason(last, Facts(adjustmentsKey: "abc12345:2")));
    }

    [Fact]
    public void AfterAPlanTheAiDidNotMake_TheAiIsAskedAgain_OnceTheHoldHasPassed()
    {
        var last = Plan(fromAi: false);

        Assert.Null(DayPlanDue.Reason(last, Facts(lastRunPlanUtc: NowUtc.AddMinutes(-5))));
        Assert.Equal("Trying again", DayPlanDue.Reason(last, Facts(lastRunPlanUtc: NowUtc.AddMinutes(-15))));
    }

    [Fact]
    public void AfterAPlanTheAiMade_NothingIsAskedAgain()
    {
        Assert.Null(DayPlanDue.Reason(Plan(fromAi: true), Facts(lastRunPlanUtc: NowUtc.AddMinutes(-60))));
    }

    [Fact]
    public void WhenNothingChanged_NothingIsDue()
    {
        Assert.Null(DayPlanDue.Reason(Plan(), Facts()));
    }

    [Fact]
    public void AWatchedCrossing_IsDue_WithTheWatchReasonAsTheTrigger()
    {
        var facts = Facts(lastRunPlanUtc: NowUtc.AddMinutes(-60), watched: Watched());

        Assert.Equal("Watched: Living room near its limit", DayPlanDue.Reason(Plan(), facts));
    }

    [Fact]
    public void AWatchedCrossing_WaitsWithinTheHold()
    {
        var facts = Facts(lastRunPlanUtc: NowUtc.AddMinutes(-5), watched: Watched());

        Assert.Null(DayPlanDue.Reason(Plan(), facts));
    }

    [Fact]
    public void ANewPrice_IsDueBeforeAWatchedCrossing()
    {
        var facts = Facts(priceFingerprint: "new", lastRunPlanUtc: NowUtc.AddMinutes(-60), watched: Watched());

        Assert.Equal("New prices", DayPlanDue.Reason(Plan(priceFingerprint: "old"), facts));
    }

    [Fact]
    public void AChangeWithinTheHold_WaitsForALaterPass()
    {
        var facts = Facts(priceFingerprint: "new", lastRunPlanUtc: NowUtc.AddMinutes(-5));

        Assert.Null(DayPlanDue.Reason(Plan(priceFingerprint: "old"), facts));
    }

    [Fact]
    public void AChangeAfterTheHold_IsDue()
    {
        var facts = Facts(priceFingerprint: "new", lastRunPlanUtc: NowUtc.AddMinutes(-15));

        Assert.Equal("New prices", DayPlanDue.Reason(Plan(priceFingerprint: "old"), facts));
    }

    [Fact]
    public void TheFirstPlanOfARun_IsNeverHeld_EvenWhenTheStoredOneIsRecent()
    {
        var facts = Facts(adjustmentsKey: "abc12345:2", lastRunPlanUtc: null);

        Assert.Equal("An adjustment changed", DayPlanDue.Reason(Plan(adjustmentsKey: "abc12345:1", madeMinutesAgo: 2), facts));
    }

    [Fact]
    public void WithNoChange_AndAPlanOfThisRun_NothingIsDue()
    {
        var facts = Facts(priceFingerprint: "old", lastRunPlanUtc: NowUtc.AddMinutes(-1));

        Assert.Null(DayPlanDue.Reason(Plan(priceFingerprint: "old"), facts));
    }

    [Fact]
    public void WhenADeviceWasChangedByHandAfterThePlan_ANewPlanIsDue()
    {
        var changed = new ManualOverride { EntityId = "climate.bastu_ac", StartedUtc = NowUtc, UntilUtc = NowUtc.AddHours(3) };

        Assert.Equal("Changed by hand: climate.bastu_ac", DayPlanDue.Reason(Plan(), Facts() with { ChangedByHand = changed }));
    }

    static DayPlanFacts Facts(
        string priceFingerprint = "prices",
        string adjustmentsKey = "abc12345:1",
        DateTimeOffset? lastRunPlanUtc = null,
        WatchEvent? watched = null)
    {
        return new DayPlanFacts(NowUtc, Today, priceFingerprint, adjustmentsKey, lastRunPlanUtc, watched);
    }

    static WatchEvent Watched()
    {
        return new WatchEvent("Living room near its limit", "Living room is 20.4 °C, under 20.5.");
    }

    static DayPlan Plan(
        DateOnly? day = null,
        string priceFingerprint = "prices",
        string adjustmentsKey = "abc12345:1",
        int madeMinutesAgo = 60,
        bool fromAi = true)
    {
        return new DayPlan(
            Day: day ?? Today,
            MadeAtUtc: NowUtc.AddMinutes(-madeMinutesAgo),
            Trigger: "First plan",
            Outlook: "A day.",
            Steps: [],
            Struck: [],
            Watch: [],
            FromAi: fromAi,
            ModelName: null,
            PriceFingerprint: priceFingerprint,
            AdjustmentsKey: adjustmentsKey);
    }
}
