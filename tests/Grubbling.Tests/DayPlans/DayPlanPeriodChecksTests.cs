using Grubbling.DayPlans;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.DayPlans;

// The period checks, each rule on its own. The home is Friday 6 November, 11:00 local. Today's prices are there, and
// tomorrow's are there unless a test leaves them out.
public sealed class DayPlanPeriodChecksTests
{
    static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");
    static readonly DateOnly Today = new(2026, 11, 6);
    static readonly DateOnly Tomorrow = new(2026, 11, 7);

    [Fact]
    public void AValidPeriod_IsKept_WithItsTimesInUtc()
    {
        var kept = Check(Period("2026-11-06", "07:00", "09:00", "expensive")).Single();

        Assert.Equal(PlannerRig.Utc(6, 6), kept.StartUtc);
        Assert.Equal(PlannerRig.Utc(6, 8), kept.EndUtc);
        Assert.Equal(DayPlanKinds.Expensive, kept.Kind);
    }

    [Fact]
    public void ACheapPeriod_IsKept()
    {
        var kept = Check(Period("2026-11-06", "13:00", "15:00", "cheap")).Single();

        Assert.Equal(DayPlanKinds.Cheap, kept.Kind);
    }

    [Fact]
    public void TheKind_IsReadWhateverItsCase_AndSpace()
    {
        var kept = Check(Period("2026-11-06", "13:00", "15:00", " Cheap ")).Single();

        Assert.Equal(DayPlanKinds.Cheap, kept.Kind);
    }

    [Theory]
    [InlineData("pricey")]
    [InlineData("")]
    [InlineData(null)]
    public void AnUnknownKind_IsDropped(string? kind)
    {
        Assert.Empty(Check(Period("2026-11-06", "07:00", "09:00", kind)));
    }

    [Theory]
    [InlineData("2026-11-05")]
    [InlineData("2026-11-08")]
    [InlineData("06/11")]
    [InlineData(null)]
    public void ADateThatIsNotTodayOrTomorrow_IsDropped(string? date)
    {
        Assert.Empty(Check(Period(date, "07:00", "09:00", "expensive")));
    }

    // An end of 00:00 is the midnight that closes the day, so the period runs to the end of the day.
    [Fact]
    public void AnEndAtMidnight_RunsToTheMidnightThatClosesTheDay()
    {
        var kept = Check(Period("2026-11-06", "22:00", "00:00", "expensive")).Single();

        Assert.Equal(PlannerRig.Utc(6, 21), kept.StartUtc);
        Assert.Equal(PlannerRig.Utc(6, 23), kept.EndUtc);
    }

    [Theory]
    [InlineData("09:00", "07:00")]
    [InlineData("08:00", "08:00")]
    public void AStartThatIsNotBeforeTheEnd_IsDropped(string start, string end)
    {
        Assert.Empty(Check(Period("2026-11-06", start, end, "expensive")));
    }

    [Theory]
    [InlineData("noon", "13:00")]
    [InlineData("12:00", "25:00")]
    public void TimesThatDoNotParse_AreDropped(string start, string end)
    {
        Assert.Empty(Check(Period("2026-11-06", start, end, "expensive")));
    }

    [Fact]
    public void ATomorrowPeriod_IsKept_WhenTomorrowsPricesAreThere()
    {
        var kept = Check(Period("2026-11-07", "07:00", "09:00", "expensive")).Single();

        Assert.Equal(PlannerRig.Utc(7, 6), kept.StartUtc);
    }

    [Fact]
    public void ATomorrowPeriod_IsDropped_WhenTomorrowHasNoPrices()
    {
        var input = Input(withTomorrow: false);

        Assert.Empty(DayPlanPeriodChecks.Check([Period("2026-11-07", "07:00", "09:00", "expensive")], Facts(input)));
    }

    [Fact]
    public void APeriodThatOverlapsAnEarlierKeptOne_IsDropped()
    {
        var kept = Check(
            Period("2026-11-06", "07:00", "09:00", "expensive"),
            Period("2026-11-06", "08:00", "10:00", "cheap"));

        Assert.Equal(PlannerRig.Utc(6, 6), Assert.Single(kept).StartUtc);
    }

    [Fact]
    public void PeriodsThatTouch_BothAreKept()
    {
        var kept = Check(
            Period("2026-11-06", "07:00", "09:00", "expensive"),
            Period("2026-11-06", "09:00", "10:00", "cheap"));

        Assert.Equal(2, kept.Count);
    }

    [Fact]
    public void AnOverlapWithADroppedPeriod_DoesNotDropTheNextOne()
    {
        var kept = Check(
            Period("2026-11-06", "09:00", "07:00", "expensive"),
            Period("2026-11-06", "08:00", "10:00", "cheap"));

        Assert.Equal(DayPlanKinds.Cheap, Assert.Single(kept).Kind);
    }

    [Fact]
    public void AtMostSixPeriods_AreKept()
    {
        var items = Enumerable.Range(0, 8)
            .Select(hour => Period("2026-11-06", $"{hour:00}:00", $"{hour:00}:30", "cheap"))
            .ToArray();

        var kept = Check(items);

        Assert.Equal(DayPlanPeriodChecks.MaxPeriods, kept.Count);
        Assert.Equal(PlannerRig.Utc(6, 4), kept.Last().StartUtc);
    }

    static List<DayPlanPeriod> Check(params ReadPeriod[] items)
    {
        return DayPlanPeriodChecks.Check(items.ToList(), Facts(Input(withTomorrow: true)));
    }

    static PeriodFacts Facts(DayPlanInput input)
    {
        return new PeriodFacts(input, Today, Zone);
    }

    static ReadPeriod Period(string? date, string? start, string? end, string? kind)
    {
        return new ReadPeriod(date, start, end, kind);
    }

    static DayPlanInput Input(bool withTomorrow)
    {
        var prices = new List<DayPrices> { Day(Today) };
        if (withTomorrow)
        {
            prices.Add(Day(Tomorrow));
        }

        return new DayPlanInput("2026-11-06 11:00", prices, [], [], string.Empty);
    }

    static DayPrices Day(DateOnly date)
    {
        return new DayPrices(date, "SEK/kWh", 0.5m, 2m, 1m, new Dictionary<string, decimal> { ["12"] = 1m });
    }
}
