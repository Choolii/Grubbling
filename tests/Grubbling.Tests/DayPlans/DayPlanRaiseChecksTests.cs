using Grubbling.DayPlans;
using Grubbling.HomeModel;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.DayPlans;

// A number that may only go up slowly, one step at a time. The home is Friday 6 November, 11:00 local, so the steps
// are in the evening, after now.
public sealed class DayPlanRaiseChecksTests
{
    const string Adjustment = "num12345";
    const string Number = "number.space_heating_temperature_control";

    // One degree at a time, and not again for 20 minutes.
    static readonly RaiseFacts Pace = new(1, 20);

    // 11:00 local on Friday 6 November, which is 10:00 UTC.
    static readonly DateTimeOffset NowUtc = PlannerRig.NowUtc;

    // Sunday 00:00 local: the last price slot ends here.
    static readonly DateTimeOffset LastPriceUtc = PlannerRig.Utc(7, 23);

    [Fact]
    public void AStaircaseOfSteps_IsKept_WhenEachRaiseKeepsThePace()
    {
        var result = Check(
            Step("20:00", "20:20", 1),
            Step("20:20", "20:40", 2),
            Step("20:40", "21:00", 3));

        Assert.Equal(3, result.Kept.Count);
        Assert.Empty(result.Struck);
    }

    [Fact]
    public void AFirstStepTwoAboveTheNormalValue_IsStruck_WithTheRaiseSentence()
    {
        var result = Check(Step("20:00", "20:20", 2));

        Assert.Empty(result.Kept);
        Assert.StartsWith("It raises 2 at once", Assert.Single(result.Struck).Reason);
    }

    [Fact]
    public void ASecondStepThatLastsTenMinutes_IsStruck_WhenTheWaitIsNotMet()
    {
        var result = Check(
            Step("20:00", "20:10", 1),
            Step("20:10", "20:30", 2));

        Assert.Single(result.Kept);
        Assert.Equal(
            "The step before lasts 10 minutes, but the setting may go up only every 20 minutes.",
            Assert.Single(result.Struck).Reason);
    }

    [Fact]
    public void AStepThatGoesDown_IsKept()
    {
        var result = Check(
            Step("20:00", "20:20", 1),
            Step("20:20", "20:40", 0));

        Assert.Equal(2, result.Kept.Count);
        Assert.Empty(result.Struck);
    }

    // After the gap the device is back at its normal 0, so a step of 2 is a raise of 2 and is struck.
    [Fact]
    public void AStepAfterAGap_StartsFromTheNormalValue_AndIsStruck()
    {
        var result = Check(
            Step("20:00", "20:20", 1),
            Step("21:00", "21:20", 2));

        Assert.Single(result.Kept);
        Assert.StartsWith("It raises 2 at once", Assert.Single(result.Struck).Reason);
    }

    // The step runs from 10:00 local, so it started before now. It goes on from the device's setting of 2.
    [Fact]
    public void ARunningStep_IsKept_WhenItRaisesFromTheCurrentSetting()
    {
        var result = Run([Step("10:00", "12:00", 3)], currentSetting: 2, normalValue: 0, raise: Pace);

        Assert.Single(result.Kept);
        Assert.Empty(result.Struck);
    }

    [Fact]
    public void ARunningStep_IsStruck_WhenTheDeviceIsTooFarBelow()
    {
        var result = Run([Step("10:00", "12:00", 3)], currentSetting: 1, normalValue: 0, raise: Pace);

        Assert.Empty(result.Kept);
        Assert.StartsWith("It raises 2 at once", Assert.Single(result.Struck).Reason);
    }

    [Fact]
    public void ARaise_IsStruck_WhenTheSettingNowIsNotKnown()
    {
        var result = Run([Step("20:00", "20:20", 1)], currentSetting: null, normalValue: null, raise: Pace);

        Assert.Empty(result.Kept);
        Assert.Equal(
            "The setting now is not known, so a slow raise cannot be checked.",
            Assert.Single(result.Struck).Reason);
    }

    [Fact]
    public void AStepTenAboveWithoutARaise_IsKept()
    {
        var result = Run([Step("20:00", "21:00", 10)], currentSetting: 0, normalValue: 0, raise: null);

        Assert.Single(result.Kept);
        Assert.Empty(result.Struck);
    }

    static StepResult Check(params ReadStep[] steps)
    {
        return Run(steps, currentSetting: 0, normalValue: 0, raise: Pace);
    }

    static StepResult Run(ReadStep[] steps, decimal? currentSetting, decimal? normalValue, RaiseFacts? raise)
    {
        var devices = new Dictionary<string, HomeDevice>
        {
            [Number] = new HomeDevice { EntityId = Number, Name = "Temperature Control", Domain = "number", State = "0" }
        };

        var facts = new StepFacts(Input(currentSetting, normalValue, raise), devices, LastPriceUtc, Zone(), NowUtc);
        return DayPlanStepChecks.Check(steps.ToList(), facts);
    }

    static ReadStep Step(string start, string end, decimal value)
    {
        return new ReadStep(Adjustment, "2026-11-06", start, end, value, "A reason");
    }

    static DayPlanInput Input(decimal? currentSetting, decimal? normalValue, RaiseFacts? raise)
    {
        var adjustment = new AdjustmentFacts(
            InstructionId: Adjustment,
            EntityId: Number,
            Name: "Temperature Control",
            Intent: "Store heat at night when the next day is expensive.",
            Text: "Raise the heat pump's offset before expensive days",
            MinValue: 0,
            MaxValue: 10,
            NormalValue: normalValue,
            CurrentSetting: currentSetting,
            CurrentTemperature: null,
            GuardBelow: null,
            GuardSensors: [],
            Lessons: [],
            ReadyBy: [],
            ReadyAtLeast: null,
            Kind: "number",
            Raise: raise);

        return new DayPlanInput("2026-11-06 11:00", [], [adjustment], [], string.Empty);
    }

    static TimeZoneInfo Zone()
    {
        return TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");
    }
}
