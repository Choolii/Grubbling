using Grubbling.Agents;
using Xunit;

namespace Grubbling.Tests.Agents.Cron;

public sealed class CronPreviewTests
{
    static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");

    // Friday 06:30 in Stockholm.
    static readonly DateTimeOffset Now = new(2026, 11, 6, 5, 30, 0, TimeSpan.Zero);

    [Fact]
    public void ShowsTheNextFiveRuns_InTheHomesLocalTime()
    {
        var preview = CronPreview.Of("0 7 * * *", Zone, Now);

        Assert.True(preview.Ok);
        Assert.Null(preview.Problem);
        Assert.Equal(
            ["2026-11-06 07:00", "2026-11-07 07:00", "2026-11-08 07:00", "2026-11-09 07:00", "2026-11-10 07:00"],
            preview.NextRuns.Select(run => run.Local));
    }

    // Today, tomorrow, and the day and date for anything later. The date names are in English whatever the browser says.
    [Fact]
    public void TheRunsAreNamedInWords()
    {
        var preview = CronPreview.Of("0 7 * * *", Zone, Now);

        Assert.Equal(
            ["today 07:00", "tomorrow 07:00", "Sun 8 Nov 07:00", "Mon 9 Nov 07:00", "Tue 10 Nov 07:00"],
            preview.NextRuns.Select(run => run.Words));
    }

    // A quarter-hour expression runs 96 times in a day, and that is what the page shows.
    [Fact]
    public void PerDay_CountsTheRunsOfTheNextTwentyFourHours()
    {
        var preview = CronPreview.Of("*/15 * * * *", Zone, Now);

        Assert.Equal(96, preview.PerDay);
    }

    // The preview does not check the agent's cap. The page shows the count, and the save refuses it, if the limit is lower.
    [Fact]
    public void PerDay_IsShownEvenWhenItIsMoreThanAnAgentMayRun()
    {
        var preview = CronPreview.Of("* * * * *", Zone, Now);

        Assert.True(preview.Ok);
        Assert.Equal(1440, preview.PerDay);
    }

    [Fact]
    public void ABadExpression_IsNotOk_WithTheProblemAndNoRuns()
    {
        var preview = CronPreview.Of("sometimes", Zone, Now);

        Assert.False(preview.Ok);
        Assert.StartsWith("This is not a cron expression: ", preview.Problem);
        Assert.Empty(preview.NextRuns);
        Assert.Equal(0, preview.PerDay);
    }

    [Fact]
    public void AnExpressionThatNeverRuns_IsNotOk()
    {
        var preview = CronPreview.Of("0 0 31 4 *", Zone, Now);

        Assert.False(preview.Ok);
        Assert.Equal("This never runs.", preview.Problem);
    }

    [Fact]
    public void NoExpression_AsksForOne()
    {
        var preview = CronPreview.Of("  ", Zone, Now);

        Assert.False(preview.Ok);
        Assert.Equal("Write a cron expression, such as 0 7 * * *.", preview.Problem);
    }

    [Fact]
    public void RunWords_SayTodayTomorrowOrTheDate()
    {
        Assert.Equal("today 14:15", CronPreview.RunWords(Local(2026, 11, 6, 14, 15), Now, Zone));
        Assert.Equal("tomorrow 06:00", CronPreview.RunWords(Local(2026, 11, 7, 6, 0), Now, Zone));
        Assert.Equal("Wed 18 Nov 08:00", CronPreview.RunWords(Local(2026, 11, 18, 8, 0), Now, Zone));
    }

    static DateTimeOffset Local(int year, int month, int day, int hour, int minute)
    {
        var local = new DateTime(year, month, day, hour, minute, 0);
        return new DateTimeOffset(local, Zone.GetUtcOffset(local));
    }
}
