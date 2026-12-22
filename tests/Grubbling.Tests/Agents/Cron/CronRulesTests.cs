using Grubbling.Agents;
using Xunit;

namespace Grubbling.Tests.Agents.Cron;

public sealed class CronRulesTests
{
    static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");

    // Friday 06:30 in Stockholm.
    static readonly DateTimeOffset Now = new(2026, 11, 6, 5, 30, 0, TimeSpan.Zero);

    [Fact]
    public void AValidExpression_HasNoProblem()
    {
        Assert.Null(CronRules.FindProblem("0 7 * * *", 24, Zone, Now));
    }

    [Fact]
    public void NoExpression_HasNoProblem_BecauseTheAgentHasNoCron()
    {
        Assert.Null(CronRules.FindProblem(null, 24, Zone, Now));
        Assert.Null(CronRules.FindProblem("   ", 24, Zone, Now));
    }

    [Fact]
    public void TextThatIsNotCron_IsSaidPlainly()
    {
        var problem = CronRules.FindProblem("every morning", 24, Zone, Now);

        Assert.NotNull(problem);
        Assert.StartsWith("This is not a cron expression: ", problem);
    }

    // The planner looks once a minute, so a seconds field is refused. Standard has five fields.
    [Fact]
    public void ASecondsField_IsRefused()
    {
        var problem = CronRules.FindProblem("0 0 7 * * *", 24, Zone, Now);

        Assert.StartsWith("This is not a cron expression: ", problem);
    }

    // Every 10 minutes is 144 runs in a day, which is more than the default limit of 24.
    [Fact]
    public void MoreRunsThanTheLimit_AreRefusedWithTheCount()
    {
        var problem = CronRules.FindProblem("*/10 * * * *", 24, Zone, Now);

        Assert.Equal(
            "This runs 144 times a day, more than the agent's limit of 24. Raise the limit or pick a sparser schedule.",
            problem);
    }

    [Fact]
    public void TheSameExpression_IsFine_WhenTheLimitIsHighEnough()
    {
        Assert.Null(CronRules.FindProblem("*/10 * * * *", 144, Zone, Now));
    }

    // With no limit, the AI's answer is checked without the cap, because the user may raise the limit.
    [Fact]
    public void WithoutALimit_TheCapIsNotChecked()
    {
        Assert.Null(CronRules.FindProblem("* * * * *", null, Zone, Now));
    }

    // April has no 31st, so the expression never fires.
    [Fact]
    public void AnExpressionThatNeverFires_IsSaidSo()
    {
        Assert.Equal("This never runs.", CronRules.FindProblem("0 0 31 4 *", 24, Zone, Now));
    }

    // L is the last day of the month, # is the second Monday and W is the weekday nearest the 15th. Cronos accepts all three
    // in the standard format, and each one fires, so each one is fine.
    [Theory]
    [InlineData("0 12 L * *")]
    [InlineData("0 9 * * 1#2")]
    [InlineData("0 6 15W * *")]
    public void LAndHashAndW_AreAccepted(string expression)
    {
        Assert.Null(CronRules.FindProblem(expression, 24, Zone, Now));
    }

    [Fact]
    public void CountPerDay_CountsTheBusiestLocalDay()
    {
        Assert.True(CronRules.TryParse("0 */6 * * *", out var expression, out _));

        // Friday from 06:30 has only 12:00 and 18:00 left, but a whole day holds 00, 06, 12 and 18.
        Assert.Equal(4, CronRules.CountPerDay(expression, Zone, Now));
    }

    // Seen live: a weekday schedule previewed on a Saturday showed 0 runs a day, and its cap was not checked.
    [Fact]
    public void AWeekdaySchedule_SavedOnASaturday_IsStillCapped()
    {
        var saturday = new DateTimeOffset(2026, 11, 14, 9, 0, 0, TimeSpan.Zero);

        var problem = CronRules.FindProblem("* * * * 1-5", 96, Zone, saturday);

        Assert.Equal("This runs 1440 times a day, more than the agent's limit of 96. Raise the limit or pick a sparser schedule.", problem);
    }
}
