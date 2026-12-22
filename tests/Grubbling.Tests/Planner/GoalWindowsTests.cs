using Grubbling.Planner;
using Grubbling.Rules;
using Xunit;

namespace Grubbling.Tests.Planner;

public sealed class GoalWindowsTests
{
    static readonly TimeZoneInfo Stockholm = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");

    // Friday 2026-11-06 at 11:00 in Stockholm, which is 10:00 UTC. In November Stockholm is one hour ahead of UTC,
    // so 06:30 local is 05:30 UTC and 18:00 local is 17:00 UTC.
    static readonly DateTimeOffset FridayMorningUtc = Utc(11, 6, 10, 0);
    static readonly TimeSpan TwoDays = TimeSpan.FromHours(48);

    [Fact]
    public void Build_ReturnsAWindowForEachDeadlineInTheHorizon()
    {
        var goal = GoalWith("06:30", "18:00");

        var windows = GoalWindows.Build(goal, FridayMorningUtc, Stockholm, TwoDays);

        // Friday 06:30 is already past. The horizon ends Sunday 10:00 UTC, so Sunday 06:30 is the last deadline in it.
        Assert.Equal(
            [
                new GoalWindow(Utc(11, 6, 17, 0), Utc(11, 6, 5, 30)),
                new GoalWindow(Utc(11, 7, 5, 30), Utc(11, 6, 17, 0)),
                new GoalWindow(Utc(11, 7, 17, 0), Utc(11, 7, 5, 30)),
                new GoalWindow(Utc(11, 8, 5, 30), Utc(11, 7, 17, 0))
            ],
            windows);
    }

    [Fact]
    public void Build_LetsTheFirstWindowStartInThePast()
    {
        // Friday's 18:00 window started at 06:30 this morning, so it is already in progress.
        var goal = GoalWith("06:30", "18:00");

        var first = GoalWindows.Build(goal, FridayMorningUtc, Stockholm, TwoDays)[0];

        Assert.True(first.StartUtc < FridayMorningUtc);
        Assert.True(first.DeadlineUtc > FridayMorningUtc);
    }

    [Fact]
    public void Build_StartsEachWindowADayBeforeItsDeadline_WhenThereIsOneReadyByTime()
    {
        var goal = GoalWith("06:30");

        var windows = GoalWindows.Build(goal, FridayMorningUtc, Stockholm, TwoDays);

        Assert.Equal(
            [
                new GoalWindow(Utc(11, 7, 5, 30), Utc(11, 6, 5, 30)),
                new GoalWindow(Utc(11, 8, 5, 30), Utc(11, 7, 5, 30))
            ],
            windows);
    }

    [Fact]
    public void Build_KeepsOnlyTheListedDays()
    {
        // Saturday only, over three days. The range holds one Saturday.
        var goal = GoalWith("06:30");
        goal.Days = ["sat"];

        var windows = GoalWindows.Build(goal, FridayMorningUtc, Stockholm, TimeSpan.FromHours(72));

        Assert.Equal([new GoalWindow(Utc(11, 7, 5, 30), Utc(11, 6, 5, 30))], windows);
    }

    [Fact]
    public void Build_UsesEveryDay_WhenDaysIsNull()
    {
        var goal = GoalWith("06:30");
        goal.Days = null;

        var windows = GoalWindows.Build(goal, FridayMorningUtc, Stockholm, TwoDays);

        Assert.Equal(2, windows.Count);
    }

    [Fact]
    public void Build_MatchesDayNamesInAnyCase()
    {
        var goal = GoalWith("06:30");
        goal.Days = ["SAT"];

        var windows = GoalWindows.Build(goal, FridayMorningUtc, Stockholm, TimeSpan.FromHours(72));

        Assert.Single(windows);
    }

    [Fact]
    public void Build_ReturnsNothing_WhenThereAreNoReadyByTimes()
    {
        var goal = new Goal { RunHours = 2, ReadyBy = null };

        var windows = GoalWindows.Build(goal, FridayMorningUtc, Stockholm, TwoDays);

        Assert.Empty(windows);
    }

    [Fact]
    public void Build_SkipsAReadyByTimeThatDoesNotParse()
    {
        // "6:30" is not HH:mm. Validation reports it, so the planner just has no deadline for it.
        var goal = GoalWith("6:30", "18:00");

        var windows = GoalWindows.Build(goal, FridayMorningUtc, Stockholm, TwoDays);

        // Only 18:00 is left: Friday and Saturday. Sunday 18:00 is past the horizon.
        Assert.Equal(2, windows.Count);
        Assert.All(windows, window => Assert.Equal(18, TimeZoneInfo.ConvertTime(window.DeadlineUtc, Stockholm).Hour));
    }

    [Fact]
    public void Build_GivesOneDeadline_WhenTheSameReadyByTimeIsListedTwice()
    {
        var goal = GoalWith("06:30", "06:30");

        var windows = GoalWindows.Build(goal, FridayMorningUtc, Stockholm, TwoDays);

        Assert.Equal(2, windows.Count);
        Assert.All(windows, window => Assert.True(window.StartUtc < window.DeadlineUtc));
    }

    [Fact]
    public void Build_MovesADeadlineInTheSpringGapAnHourLater()
    {
        // On 2026-03-29 the clocks jump from 02:00 to 03:00, so 02:30 does not exist. It becomes 03:30 summer time,
        // which is 01:30 UTC.
        var goal = GoalWith("02:30");
        var nowUtc = Utc(3, 28, 12, 0);

        var windows = GoalWindows.Build(goal, nowUtc, Stockholm, TwoDays);

        Assert.Equal(
            [
                new GoalWindow(Utc(3, 29, 1, 30), Utc(3, 28, 1, 30)),
                new GoalWindow(Utc(3, 30, 0, 30), Utc(3, 29, 1, 30))
            ],
            windows);
    }

    [Fact]
    public void Build_UsesTheFirstOccurrenceOfAnAmbiguousTime_OnTheDayTheClocksGoBack()
    {
        // On 2026-10-25 the clocks go back from 03:00 summer time to 02:00, so 02:30 happens twice. Only the first
        // one (summer time, 00:30 UTC) is a deadline. The second one (01:30 UTC) is not.
        var goal = GoalWith("02:30");
        var nowUtc = Utc(10, 24, 12, 0);

        var windows = GoalWindows.Build(goal, nowUtc, Stockholm, TwoDays);

        Assert.Equal(
            [
                new GoalWindow(Utc(10, 25, 0, 30), Utc(10, 24, 0, 30)),
                new GoalWindow(Utc(10, 26, 1, 30), Utc(10, 25, 1, 30))
            ],
            windows);
    }

    static Goal GoalWith(params string[] readyBy)
    {
        return new Goal
        {
            EntityId = "switch.water_heater",
            RunHours = 2,
            ReadyBy = readyBy.ToList(),
            Days = null
        };
    }

    static DateTimeOffset Utc(int month, int day, int hour, int minute)
    {
        return new DateTimeOffset(2026, month, day, hour, minute, 0, TimeSpan.Zero);
    }
}
