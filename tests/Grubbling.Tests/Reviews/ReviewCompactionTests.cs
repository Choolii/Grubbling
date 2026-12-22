using Grubbling.Reviews;
using Xunit;

namespace Grubbling.Tests.Reviews;

public sealed class ReviewCompactionTests
{
    // Thursday 19 November 2026. The week of 26 October ends on Sunday 1 November, which is 18 days old.
    static readonly DateOnly Today = new(2026, 11, 19);

    [Fact]
    public void Fold_FoldsAWholeWeek_WhenItsSundayIsOlderThanTwoWeeks()
    {
        var data = new ReviewData
        {
            Days = [Day(2026, 10, 27), Day(2026, 11, 1), Day(2026, 11, 5)]
        };

        ReviewCompaction.Fold(data, Today);

        Assert.Equal([new DateOnly(2026, 11, 5)], data.Days.Select(day => day.Day));
        var week = Assert.Single(data.Weeks);
        Assert.Equal(new DateOnly(2026, 10, 26), week.WeekStart);
    }

    [Fact]
    public void Fold_DoesNotFoldAWeek_WhileItsSundayIsStillYoungEnough()
    {
        // The week of 2 November ends on 8 November, which is 11 days old, so its days stay in full.
        var data = new ReviewData { Days = [Day(2026, 11, 2), Day(2026, 11, 5)] };

        ReviewCompaction.Fold(data, Today);

        Assert.Equal(2, data.Days.Count);
        Assert.Empty(data.Weeks);
    }

    [Fact]
    public void Fold_DoesNotFoldAWeek_WhenItsSundayIsExactlyFourteenDaysOld()
    {
        // Sunday 1 November is 14 days old on 15 November. Only older days are folded, so this week stays.
        var data = new ReviewData { Days = [Day(2026, 10, 27), Day(2026, 11, 1)] };

        ReviewCompaction.Fold(data, new DateOnly(2026, 11, 15));

        Assert.Equal(2, data.Days.Count);
        Assert.Empty(data.Weeks);
    }

    [Fact]
    public void Fold_DeletesWeekSummaries_OlderThanTwelveWeeks()
    {
        var data = new ReviewData
        {
            Weeks =
            [
                new WeekSummary { WeekStart = Today.AddDays(-84) },
                new WeekSummary { WeekStart = Today.AddDays(-85) }
            ]
        };

        ReviewCompaction.Fold(data, Today);

        Assert.Equal([Today.AddDays(-84)], data.Weeks.Select(week => week.WeekStart));
    }

    [Fact]
    public void WeekSummary_HasTheTotalsOfItsDays()
    {
        var first = Day(2026, 10, 27) with
        {
            Goals = [Goal(met: true, saved: 1.00m), Goal(met: false)],
            Rules = [new RuleReview { Missed = true }, new RuleReview()],
            ManualChanges = new Dictionary<string, int> { ["switch.floor_heat"] = 2 },
            Problems = [new ReviewProblem("Sensor", 2)],
            AiNote = "Water heater was late."
        };

        var second = Day(2026, 11, 1) with
        {
            Goals = [Goal(met: true, saved: 2.50m)],
            Rules = [new RuleReview()],
            ManualChanges = new Dictionary<string, int> { ["switch.floor_heat"] = 1 },
            Problems = [new ReviewProblem("Sensor", 1), new ReviewProblem("Water", 4)],
            AiNote = "Floor heat was changed by hand."
        };

        var data = new ReviewData { Days = [first, second] };
        ReviewCompaction.Fold(data, Today);

        var week = Assert.Single(data.Weeks);
        Assert.Equal(2, week.GoalsMet);
        Assert.Equal(3, week.GoalsTotal);
        Assert.Equal(2, week.RulesFollowed);
        Assert.Equal(3, week.RulesTotal);
        Assert.Equal(3, week.ManualChanges);
        Assert.Equal(3.50m, week.Saved);
        Assert.Equal("SEK", week.SavedUnit);
        Assert.Equal([new ReviewProblem("Water", 4), new ReviewProblem("Sensor", 3)], week.TopProblems);
        Assert.Equal("Water heater was late. | Floor heat was changed by hand.", week.Notes);
    }

    [Fact]
    public void WeekSummary_CutsTheNotesTo300Characters()
    {
        var longNote = new string('a', 250);
        var days = new List<DayReview>
        {
            Day(2026, 10, 27) with { AiNote = longNote },
            Day(2026, 10, 28) with { AiNote = longNote }
        };

        var week = WeekSummaryMaker.Make(new DateOnly(2026, 10, 26), days);

        Assert.Equal(WeekSummaryMaker.MaxNotesLength, week.Notes.Length);
    }

    [Theory]
    [InlineData(2026, 11, 5, 2026, 11, 2)]
    [InlineData(2026, 11, 2, 2026, 11, 2)]
    [InlineData(2026, 11, 8, 2026, 11, 2)]
    public void WeekStartOf_IsTheMondayOfTheWeek(int year, int month, int day, int mondayYear, int mondayMonth, int mondayDay)
    {
        Assert.Equal(new DateOnly(mondayYear, mondayMonth, mondayDay), ReviewCompaction.WeekStartOf(new DateOnly(year, month, day)));
    }

    static DayReview Day(int year, int month, int day)
    {
        return new DayReview { Day = new DateOnly(year, month, day), Score = "no problems" };
    }

    static GoalReview Goal(bool met, decimal? saved = null)
    {
        return new GoalReview { EntityId = "switch.water_heater", Met = met, Saved = saved, Unit = "SEK/kWh" };
    }
}
