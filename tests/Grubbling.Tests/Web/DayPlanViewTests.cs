using Grubbling.DayPlans;
using Grubbling.Tests.Fakes;
using Grubbling.Web;
using Xunit;

namespace Grubbling.Tests.Web;

// The periods on the day plan's page: local days and times, so a stretch reads the way the price chart shows it.
public sealed class DayPlanViewTests
{
    static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");

    [Fact]
    public void Periods_ShowTheirLocalDayAndTimes()
    {
        var period = new DayPlanPeriod(PlannerRig.Utc(6, 6), PlannerRig.Utc(6, 8), DayPlanKinds.Expensive);

        var view = DayPlanView.Of(PlanWith(period), Zone, []);

        var shown = Assert.Single(view.Periods);
        Assert.Equal("2026-11-06", shown.Date);
        Assert.Equal("07:00", shown.Start);
        Assert.Equal("09:00", shown.End);
        Assert.Equal(DayPlanKinds.Expensive, shown.Kind);
    }

    // A stretch that ends at midnight shows "00:00", the same as a step does.
    [Fact]
    public void APeriodEndingAtMidnight_ShowsZeroZeroAsItsEnd()
    {
        var period = new DayPlanPeriod(PlannerRig.Utc(6, 21), PlannerRig.Utc(6, 23), DayPlanKinds.Cheap);

        var shown = Assert.Single(DayPlanView.Of(PlanWith(period), Zone, []).Periods);

        Assert.Equal("22:00", shown.Start);
        Assert.Equal("00:00", shown.End);
    }

    [Fact]
    public void APlanWithoutPeriods_HasNone()
    {
        var view = DayPlanView.Of(PlanWith(), Zone, []);

        Assert.Empty(view.Periods);
    }

    static DayPlan PlanWith(params DayPlanPeriod[] periods)
    {
        return new DayPlan(
            Day: new DateOnly(2026, 11, 6),
            MadeAtUtc: PlannerRig.NowUtc,
            Trigger: "First plan",
            Outlook: "Expensive morning.",
            Steps: [],
            Struck: [],
            Watch: [],
            FromAi: true,
            ModelName: null,
            PriceFingerprint: "prices",
            AdjustmentsKey: "abc12345:1")
        {
            Periods = periods.ToList()
        };
    }
}
