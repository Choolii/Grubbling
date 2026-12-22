using Grubbling.DayPlans;
using Grubbling.HomeModel;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.DayPlans;

// The steps of a switch that may wait for a quota. The home is Friday 6 November, 11:00 local. Such a switch is on in
// its steps, with no setting, and it is not held to an expensive stretch: it may wait for cheap hours.
public sealed class DayPlanQuotaStepTests
{
    const string InstructionId = "quota123";
    const string Charger = "switch.ev_charger_enable";

    [Fact]
    public void AStepOutsideAnyExpensiveStretch_IsKept_AsTurningOn()
    {
        var result = Check(Step("13:00", "14:00", value: null));

        var kept = Assert.Single(result.Kept);
        Assert.True(kept.TurnsOn);
        Assert.Equal(0m, kept.Value);
        Assert.Equal(PlannerRig.Utc(6, 12), kept.StartUtc);
        Assert.Equal(PlannerRig.Utc(6, 13), kept.EndUtc);
    }

    [Fact]
    public void AValueTheAiWrote_IsNotUsed()
    {
        var result = Check(Step("13:00", "14:00", value: 99));

        Assert.Equal(0m, Assert.Single(result.Kept).Value);
    }

    [Fact]
    public void AStepInsideACheapStretch_IsKept()
    {
        var cheap = new DayPlanPeriod(PlannerRig.Utc(6, 12), PlannerRig.Utc(6, 14), DayPlanKinds.Cheap);

        var result = Check([Step("13:00", "14:00", value: null)], [cheap]);

        Assert.Single(result.Kept);
    }

    static StepResult Check(params ReadStep[] steps)
    {
        return Check(steps, []);
    }

    static StepResult Check(ReadStep[] steps, List<DayPlanPeriod> periods)
    {
        var devices = new Dictionary<string, HomeDevice>
        {
            [Charger] = new HomeDevice { EntityId = Charger, Name = "EV charger", Domain = "switch", State = "off" }
        };

        var zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");
        var facts = new StepFacts(Input(), devices, PlannerRig.Utc(7, 23), zone, PlannerRig.NowUtc, periods);
        return DayPlanStepChecks.Check(steps.ToList(), facts);
    }

    static ReadStep Step(string start, string end, decimal? value)
    {
        return new ReadStep(InstructionId, "2026-11-06", start, end, value, "Cheap hours");
    }

    static DayPlanInput Input()
    {
        var adjustment = new AdjustmentFacts(
            InstructionId: InstructionId,
            EntityId: Charger,
            Name: "EV charger",
            Intent: "Charge the car by Sunday, in the cheapest hours.",
            Text: "Charge the car 10 kWh each week",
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
            Kind: "switch",
            Quota: new QuotaFacts(10m, QuotaUnits.Kwh, 7, "2026-11-13 00:00", 0m, 10m, 1.43m, 168m, 7m));

        return new DayPlanInput("2026-11-06 11:00", [], [adjustment], [], string.Empty);
    }
}
