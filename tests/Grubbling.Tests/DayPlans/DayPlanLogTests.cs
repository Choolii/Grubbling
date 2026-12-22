using Grubbling.DayPlans;
using Grubbling.Executor;
using Grubbling.Prices;
using Grubbling.Tests.Fakes;
using Grubbling.Timeline;
using Xunit;

namespace Grubbling.Tests.DayPlans;

// What the log and the timeline say about a day plan. The lines are the words the user reads.
public sealed class DayPlanLogTests
{
    static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");

    static readonly DateOnly Day = new(2026, 11, 6);

    [Fact]
    public void Details_HaveOneLinePerKeptStep_ThenOneForEachStruckStep()
    {
        var plan = Plan(
            Step(Day, 7, 10, 18m, "Cheap enough"),
            Step(Day, 12, 13, 21m, "Dear hour"));
        plan = plan with { Struck = [new DayPlanStrike("2026-11-06 14:00–15:00, 25 °C", "25 °C is outside 17–21 °C.")] };

        var details = DayPlanLog.Details(plan, Zone);

        Assert.Equal(["07:00–10:00", "12:00–13:00", "Struck"], details.Select(detail => detail.Label));
        Assert.Equal("18 °C — Cheap enough", details[0].Value);
        Assert.Equal("21 °C — Dear hour", details[1].Value);
        Assert.Equal("2026-11-06 14:00–15:00, 25 °C — 25 °C is outside 17–21 °C.", details[2].Value);
    }

    [Fact]
    public void ATomorrowStep_SaysTomorrow()
    {
        var plan = Plan(Step(Day.AddDays(1), 7, 10, 18m, "Tomorrow's cheap morning"));

        var detail = Assert.Single(DayPlanLog.Details(plan, Zone));

        Assert.Equal("Tomorrow 07:00–10:00", detail.Label);
    }

    [Fact]
    public void TheTimeline_ShowsTheDayPlanAsADecision_WithTheOutlook()
    {
        var entry = new LogEntry
        {
            TimeUtc = PlannerRig.Utc(6, 10),
            Kind = LogKinds.DayPlan,
            Message = "Expensive morning, cheap evening.",
            Details = [],
            Blocks = []
        };

        var timeline = TimelineLogEvents.From([entry], Zone, new Dictionary<string, string?>());

        var item = Assert.Single(timeline);
        Assert.Equal(TimelineTypes.Decision, item.Type);
        Assert.Equal("Planned the day", item.Title);
        Assert.Equal("Expensive morning, cheap evening.", item.Why);
        Assert.Equal(TimelineTints.Info, item.Tint);
    }

    static DayPlan Plan(params DayPlanStep[] steps)
    {
        return new DayPlan(
            Day: Day,
            MadeAtUtc: PlannerRig.Utc(6, 10),
            Trigger: "First plan",
            Outlook: "A day.",
            Steps: steps.ToList(),
            Struck: [],
            Watch: [],
            FromAi: true,
            ModelName: "Test AI · test-model",
            PriceFingerprint: "prices",
            AdjustmentsKey: "abc12345:1");
    }

    // A step between two whole local hours on the given day.
    static DayPlanStep Step(DateOnly day, int startHour, int endHour, decimal value, string reason)
    {
        return new DayPlanStep(
            "abc12345",
            "climate.heat_pump",
            LocalHour(day, startHour),
            LocalHour(day, endHour),
            value,
            reason);
    }

    static DateTimeOffset LocalHour(DateOnly day, int hour)
    {
        return PriceTime.LocalToUtc(Zone, day.ToDateTime(new TimeOnly(hour, 0)))!.Value;
    }
}
