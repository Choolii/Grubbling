using Grubbling.DayPlans;
using Grubbling.HomeModel;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.DayPlans;

// The steps of a switch that is on when it is expensive. The home is Friday 6 November, 11:00 local, and the plan marks
// 17:00–19:00 local (16:00–18:00 UTC) as expensive.
public sealed class DayPlanSwitchStepTests
{
    const string InstructionId = "mode1234";
    const string Mode = "input_boolean.acute_power_mode";

    [Fact]
    public void AStepInsideAnExpensiveStretch_IsKept_AsTurningOn()
    {
        var result = Check(Step("17:30", "18:30", value: null));

        var kept = Assert.Single(result.Kept);
        Assert.True(kept.TurnsOn);
        Assert.Equal(0m, kept.Value);
        Assert.Equal(PlannerRig.Utc(6, 16, 30), kept.StartUtc);
    }

    [Fact]
    public void AValueTheAiWrote_IsNotUsed()
    {
        var result = Check(Step("17:00", "19:00", value: 21));

        Assert.Equal(0m, Assert.Single(result.Kept).Value);
    }

    [Fact]
    public void AStepOutsideTheExpensiveStretches_IsStruck()
    {
        var result = Check(Step("16:00", "18:00", value: null));

        Assert.Empty(result.Kept);
        var strike = Assert.Single(result.Struck);
        Assert.Equal("A switch is turned on only inside a stretch the plan marks as expensive.", strike.Reason);
    }

    [Fact]
    public void ACheapStretch_DoesNotCount()
    {
        var cheap = new DayPlanPeriod(PlannerRig.Utc(6, 12), PlannerRig.Utc(6, 14), DayPlanKinds.Cheap);

        var result = Check([Step("13:00", "14:00", value: null)], [cheap]);

        Assert.Empty(result.Kept);
    }

    static StepResult Check(params ReadStep[] steps)
    {
        var expensive = new DayPlanPeriod(PlannerRig.Utc(6, 16), PlannerRig.Utc(6, 18), DayPlanKinds.Expensive);
        return Check(steps, [expensive]);
    }

    static StepResult Check(ReadStep[] steps, List<DayPlanPeriod> periods)
    {
        var devices = new Dictionary<string, HomeDevice>
        {
            [Mode] = new HomeDevice { EntityId = Mode, Name = "Akut hög el", Domain = "input_boolean", State = "off" }
        };

        var zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");
        var facts = new StepFacts(Input(), devices, PlannerRig.Utc(7, 23), zone, PlannerRig.NowUtc, periods);
        return DayPlanStepChecks.Check(steps.ToList(), facts);
    }

    static ReadStep Step(string start, string end, decimal? value)
    {
        return new ReadStep(InstructionId, "2026-11-06", start, end, value, "Price peak");
    }

    static DayPlanInput Input()
    {
        var adjustment = new AdjustmentFacts(
            InstructionId: InstructionId,
            EntityId: Mode,
            Name: "Akut hög el",
            Intent: "Always over 6 kr/kWh, and during short price peaks.",
            Text: "Turn on acute power mode when electricity is expensive",
            MinValue: 0,
            MaxValue: 0,
            NormalValue: null,
            CurrentSetting: null,
            CurrentTemperature: null,
            GuardBelow: null,
            GuardSensors: [],
            Lessons: [],
            ReadyBy: [],
            ReadyAtLeast: null,
            Kind: "input_boolean",
            OnWhenExpensive: true);

        return new DayPlanInput("2026-11-06 11:00", [], [adjustment], [], string.Empty);
    }
}
