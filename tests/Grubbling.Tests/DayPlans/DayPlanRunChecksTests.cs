using Grubbling.DayPlans;
using Grubbling.HomeModel;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.DayPlans;

// The runs the AI plans for a sauna's heat pump: 45 minutes at most, 120 inside a stretch the plan calls cheap, and a
// rest of 15 minutes between two runs. Now is 11:00 local on Friday 6 November.
public sealed class DayPlanRunChecksTests
{
    const string Sauna = "sauna123";
    const string HeatPump = "climate.bastu_ac";

    static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");

    // 14:00–17:00 local, which is 13:00–16:00 UTC.
    static readonly DayPlanPeriod CheapAfternoon = new(PlannerRig.Utc(6, 13), PlannerRig.Utc(6, 16), DayPlanKinds.Cheap);

    [Fact]
    public void ARunOfFortyFiveMinutes_IsKept()
    {
        var result = Check([], Step("12:00", "12:45"));

        var kept = Assert.Single(result.Kept);
        Assert.False(kept.Cheap);
    }

    [Fact]
    public void ALongerRun_OutsideACheapStretch_IsStruck()
    {
        var result = Check([CheapAfternoon], Step("12:00", "13:00"));

        var strike = Assert.Single(result.Struck);
        Assert.Equal("A run of 60 minutes is longer than the 45 allowed outside a cheap stretch.", strike.Reason);
    }

    [Fact]
    public void ALongerRun_InsideACheapStretch_IsKept_AndMarkedCheap()
    {
        var result = Check([CheapAfternoon], Step("14:00", "16:00"));

        var kept = Assert.Single(result.Kept);
        Assert.True(kept.Cheap);
    }

    [Fact]
    public void ARunLongerThanTheCheapLimit_IsStruck()
    {
        var result = Check([CheapAfternoon], Step("14:00", "16:30"));

        Assert.Equal("A run of 150 minutes is longer than the 120 allowed.", Assert.Single(result.Struck).Reason);
    }

    [Fact]
    public void ARunTooCloseToTheOneBefore_IsStruck()
    {
        var result = Check([], Step("12:00", "12:45"), Step("12:50", "13:30"), Step("13:00", "13:30"));

        Assert.Equal(2, result.Kept.Count);
        Assert.Equal("It starts less than 15 minutes from another run, so the two would be one long run.", Assert.Single(result.Struck).Reason);
    }

    static StepResult Check(List<DayPlanPeriod> periods, params ReadStep[] steps)
    {
        var devices = new Dictionary<string, HomeDevice>
        {
            [HeatPump] = new HomeDevice { EntityId = HeatPump, Name = "Bastu AC", Domain = "climate" }
        };

        var facts = new StepFacts(Input(), devices, PlannerRig.Utc(7, 23), Zone, PlannerRig.NowUtc, periods);
        return DayPlanStepChecks.Check(steps.ToList(), facts);
    }

    static ReadStep Step(string start, string end)
    {
        return new ReadStep(Sauna, "2026-11-06", start, end, 20m, "Cheap hours");
    }

    static DayPlanInput Input()
    {
        var adjustment = new AdjustmentFacts(
            InstructionId: Sauna,
            EntityId: HeatPump,
            Name: "Bastu AC",
            Intent: "Keep the cabin dry",
            Text: "Keep the sauna at 16 °C or more",
            MinValue: 16,
            MaxValue: 22,
            NormalValue: null,
            CurrentSetting: 18,
            CurrentTemperature: 17.1m,
            GuardBelow: 16,
            GuardSensors: [],
            Lessons: [],
            ReadyBy: [],
            ReadyAtLeast: null,
            Kind: "climate",
            Runs: new RunFacts("heat", 45, 120, 15, IsOn: false));

        return new DayPlanInput("2026-11-06 11:00", [], [adjustment], [], string.Empty);
    }
}
