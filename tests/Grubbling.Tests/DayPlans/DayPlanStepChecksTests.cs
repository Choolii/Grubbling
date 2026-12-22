using Grubbling.DayPlans;
using Grubbling.HomeModel;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.DayPlans;

// Each limit that code owns, checked on its own. The home is Friday 6 November, 11:00 local. The prices end at the
// start of Sunday, local time, so tomorrow's prices are there.
public sealed class DayPlanStepChecksTests
{
    const string Adjustment = "abc12345";
    const string HeatPump = "climate.heat_pump";

    // 11:00 local on Friday 6 November, which is 10:00 UTC.
    static readonly DateTimeOffset NowUtc = PlannerRig.NowUtc;

    // Sunday 00:00 local: the last price slot ends here.
    static readonly DateTimeOffset LastPriceUtc = PlannerRig.Utc(7, 23);

    [Fact]
    public void AValidStep_IsKept_WithItsTimesInUtc()
    {
        var result = Check(Step("2026-11-06", "12:00", "13:00", 18));

        var kept = Assert.Single(result.Kept);
        Assert.Equal(PlannerRig.Utc(6, 11), kept.StartUtc);
        Assert.Equal(PlannerRig.Utc(6, 12), kept.EndUtc);
        Assert.Equal(HeatPump, kept.EntityId);
        Assert.Equal(18m, kept.Value);
        Assert.Empty(result.Struck);
    }

    [Fact]
    public void AStepThatStartedBeforeNow_IsKept_WithItsStartMovedToNow()
    {
        var result = Check(Step("2026-11-06", "10:00", "12:00", 18));

        var kept = Assert.Single(result.Kept);
        Assert.Equal(NowUtc, kept.StartUtc);
        Assert.Equal(PlannerRig.Utc(6, 11), kept.EndUtc);
    }

    [Fact]
    public void AStepThatEndsAtMidnight_EndsWhenTheDayEnds()
    {
        var result = Check(Step("2026-11-06", "22:00", "00:00", 18));

        var kept = Assert.Single(result.Kept);
        Assert.Equal(PlannerRig.Utc(6, 21), kept.StartUtc);
        Assert.Equal(PlannerRig.Utc(6, 23), kept.EndUtc);
    }

    [Fact]
    public void AStepTomorrow_IsKept_WhenTomorrowsPricesAreThere()
    {
        var result = Check(Step("2026-11-07", "07:00", "10:00", 18));

        var kept = Assert.Single(result.Kept);
        Assert.Equal(PlannerRig.Utc(7, 6), kept.StartUtc);
    }

    [Fact]
    public void AStepThatIsNotAnActiveAdjustment_IsStruck()
    {
        var result = Check(Step("2026-11-06", "12:00", "13:00", 18, instructionId: "zzz99999"));

        Assert.Empty(result.Kept);
        Assert.Equal("Not one of the active adjustments.", Assert.Single(result.Struck).Reason);
    }

    [Fact]
    public void AStepWithoutAnInstructionId_IsStruck()
    {
        var result = Check(Step("2026-11-06", "12:00", "13:00", 18, instructionId: null));

        Assert.Equal("Not one of the active adjustments.", Assert.Single(result.Struck).Reason);
    }

    [Fact]
    public void AStepOnAProtectedDevice_IsStruck()
    {
        var result = Run([Step("2026-11-06", "12:00", "13:00", 18)], Devices(isProtected: true));

        Assert.Equal("climate.heat_pump is protected, so Grubbling will not plan it.", Assert.Single(result.Struck).Reason);
    }

    [Fact]
    public void AStepWithoutAValue_IsStruck()
    {
        var result = Check(Step("2026-11-06", "12:00", "13:00", value: null));

        Assert.Equal("The value is missing.", Assert.Single(result.Struck).Reason);
    }

    [Theory]
    [InlineData(25)]
    [InlineData(16)]
    public void AValueOutsideTheLimits_IsStruck_WithTheLimits(int value)
    {
        var result = Check(Step("2026-11-06", "12:00", "13:00", value));

        Assert.Equal($"{value} °C is outside 17–21 °C.", Assert.Single(result.Struck).Reason);
    }

    [Fact]
    public void AValueOnTheLimit_IsKept()
    {
        var result = Check(Step("2026-11-06", "12:00", "13:00", 21));

        Assert.Single(result.Kept);
    }

    [Theory]
    [InlineData("06/11", "12:00", "13:00")]
    [InlineData("2026-11-06", "noon", "13:00")]
    [InlineData("2026-11-06", "12:00", "25:00")]
    public void TimesThatDoNotParse_AreStruck(string date, string start, string end)
    {
        var result = Check(Step(date, start, end, 18));

        Assert.Equal("The date or times are not valid.", Assert.Single(result.Struck).Reason);
    }

    [Fact]
    public void AStepThatEndsWhenItStarts_IsStruck()
    {
        var result = Check(Step("2026-11-06", "13:00", "13:00", 18));

        Assert.Equal("It does not end after it starts.", Assert.Single(result.Struck).Reason);
    }

    [Fact]
    public void AStepThatEndsInThePast_IsStruck()
    {
        var result = Check(Step("2026-11-06", "08:00", "10:00", 18));

        Assert.Equal("It ends in the past.", Assert.Single(result.Struck).Reason);
    }

    [Fact]
    public void AStepBeyondTheLastPrice_IsStruck()
    {
        var result = Check(Step("2026-11-08", "01:00", "02:00", 18));

        Assert.Equal("It lies beyond the last price.", Assert.Single(result.Struck).Reason);
    }

    [Fact]
    public void AStepThatOverlapsAnEarlierStepOfTheDevice_IsStruck()
    {
        var result = Check(
            Step("2026-11-06", "12:00", "14:00", 18),
            Step("2026-11-06", "13:00", "15:00", 19));

        Assert.Single(result.Kept);
        Assert.Equal("It overlaps an earlier step for the same device.", Assert.Single(result.Struck).Reason);
    }

    [Fact]
    public void StepsThatTouch_DoNotOverlap()
    {
        var result = Check(
            Step("2026-11-06", "12:00", "13:00", 18),
            Step("2026-11-06", "13:00", "14:00", 19));

        Assert.Equal(2, result.Kept.Count);
        Assert.Empty(result.Struck);
    }

    [Fact]
    public void AStruckStep_KeepsWhatTheAiAskedFor_InItsSummary()
    {
        var result = Check(Step("2026-11-06", "12:00", "13:00", 25));

        Assert.Equal("2026-11-06 12:00–13:00, 25 °C", Assert.Single(result.Struck).Summary);
    }

    // The ready time is 12:30, so its lead window is 10:30–12:30. The step is 12:00–13:00.
    [Fact]
    public void ALoweringInTheLeadWindow_IsStruck_WithTheReadySentence()
    {
        var result = CheckWithReadyBy("12:30", 19m, Step("2026-11-06", "12:00", "13:00", 18));

        Assert.Equal(
            "It holds the setting under 19 °C within 2 hours of 12:30, when it must be ready.",
            Assert.Single(result.Struck).Reason);
    }

    [Fact]
    public void ARaiseInTheLeadWindow_IsKept()
    {
        var result = CheckWithReadyBy("12:30", 19m, Step("2026-11-06", "12:00", "13:00", 21));

        Assert.Single(result.Kept);
        Assert.Empty(result.Struck);
    }

    // The ready time is 14:00, so its lead window opens at 12:00. A lowering that ends at 12:00 is not in it.
    [Fact]
    public void ALoweringThatEndsWhenTheLeadWindowOpens_IsKept()
    {
        var result = CheckWithReadyBy("14:00", 19m, Step("2026-11-06", "10:00", "12:00", 18));

        Assert.Single(result.Kept);
        Assert.Empty(result.Struck);
    }

    // A lowering that starts at the ready time is running then, so it is struck.
    [Fact]
    public void ALoweringThatStartsAtTheReadyTime_IsStruck()
    {
        var result = CheckWithReadyBy("12:00", 19m, Step("2026-11-06", "12:00", "13:00", 18));

        Assert.Single(result.Struck);
    }

    // The ready time is 00:30 on the day after, so its lead window starts at 22:30 on the step's day.
    [Fact]
    public void ALoweringAcrossMidnight_IsStruck_WhenItLiesInTheNextDaysLeadWindow()
    {
        var result = CheckWithReadyBy("00:30", 19m, Step("2026-11-06", "23:00", "00:00", 18));

        Assert.Equal(
            "It holds the setting under 19 °C within 2 hours of 00:30, when it must be ready.",
            Assert.Single(result.Struck).Reason);
    }

    [Fact]
    public void AValueOfTheReadyLevel_IsKept_InTheLeadWindow()
    {
        var result = CheckWithReadyBy("12:30", 19m, Step("2026-11-06", "12:00", "13:00", 19));

        Assert.Single(result.Kept);
    }

    static StepResult Check(params ReadStep[] steps)
    {
        return Run(steps, Devices(isProtected: false));
    }

    static StepResult CheckWithReadyBy(string readyTime, decimal readyAtLeast, params ReadStep[] steps)
    {
        var facts = new StepFacts(Input([readyTime], readyAtLeast), Devices(isProtected: false), LastPriceUtc, Zone(), NowUtc);
        return DayPlanStepChecks.Check(steps.ToList(), facts);
    }

    static StepResult Run(ReadStep[] steps, Dictionary<string, HomeDevice> devices)
    {
        var facts = new StepFacts(Input(), devices, LastPriceUtc, Zone(), NowUtc);
        return DayPlanStepChecks.Check(steps.ToList(), facts);
    }

    static ReadStep Step(string? date, string? start, string? end, decimal? value, string? instructionId = Adjustment)
    {
        return new ReadStep(instructionId, date, start, end, value, "A reason");
    }

    static DayPlanInput Input(List<string>? readyBy = null, decimal? readyAtLeast = null)
    {
        var adjustment = new AdjustmentFacts(
            InstructionId: Adjustment,
            EntityId: HeatPump,
            Name: "Heat pump",
            Intent: "Save money",
            Text: "Keep the heat pump low when it is expensive",
            MinValue: 17,
            MaxValue: 21,
            NormalValue: null,
            CurrentSetting: 20,
            CurrentTemperature: 20.4m,
            GuardBelow: null,
            GuardSensors: [],
            Lessons: [],
            ReadyBy: readyBy ?? [],
            ReadyAtLeast: readyAtLeast,
            Kind: "climate");

        return new DayPlanInput("2026-11-06 11:00", [], [adjustment], [], string.Empty);
    }

    static Dictionary<string, HomeDevice> Devices(bool isProtected)
    {
        return new Dictionary<string, HomeDevice>
        {
            [HeatPump] = new HomeDevice { EntityId = HeatPump, Name = "Heat pump", Domain = "climate", IsProtected = isProtected }
        };
    }

    static TimeZoneInfo Zone()
    {
        return TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");
    }
}
