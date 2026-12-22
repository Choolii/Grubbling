using Grubbling.Rules;
using Xunit;

namespace Grubbling.Tests.Rules;

// The ready-by rule on its own. Times are local in Stockholm, on Friday 6 November unless a test says otherwise.
public sealed class ReadyByRuleTests
{
    static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");

    const string SixThirty = "06:30";

    [Fact]
    public void ASpanInsideTheLeadWindow_GivesTheSentence()
    {
        // The window of 06:30 is 04:30 to 06:30.
        var problem = Problem([SixThirty], 45m, Local(5, 0), Local(5, 30), 40m);

        Assert.Equal("It holds the setting under 45 °C within 2 hours of 06:30, when it must be ready.", problem);
    }

    [Fact]
    public void ASpanThatEndsWhenTheWindowOpens_IsNotInIt()
    {
        var problem = Problem([SixThirty], 45m, Local(3, 0), Local(4, 30), 40m);

        Assert.Null(problem);
    }

    [Fact]
    public void ASpanThatStartsAtTheReadyTime_IsInIt()
    {
        var problem = Problem([SixThirty], 45m, Local(6, 30), Local(7, 0), 40m);

        Assert.NotNull(problem);
    }

    [Fact]
    public void ASpanAfterTheReadyTime_IsNotInIt()
    {
        var problem = Problem([SixThirty], 45m, Local(6, 31), Local(7, 0), 40m);

        Assert.Null(problem);
    }

    // The window of 00:30 on the next day opens at 22:30 today, so a point at 23:45 today is inside it.
    [Fact]
    public void AMomentBeforeMidnight_IsInTheWindowOfTheNextDaysReadyTime()
    {
        var problem = Problem(["00:30"], 45m, Local(23, 45), Local(23, 45), 40m);

        Assert.Equal("It holds the setting under 45 °C within 2 hours of 00:30, when it must be ready.", problem);
    }

    // The window opens at 04:30, so a point at that exact moment is not yet in it, and a point a minute later is.
    [Fact]
    public void APoint_IsInTheWindow_OnlyAfterItOpens()
    {
        Assert.Null(Problem([SixThirty], 45m, Local(4, 30), Local(4, 30), 40m));
        Assert.NotNull(Problem([SixThirty], 45m, Local(4, 31), Local(4, 31), 40m));
    }

    [Fact]
    public void AValueAtOrOverTheReadyLevel_IsNeverAProblem()
    {
        Assert.Null(Problem([SixThirty], 45m, Local(5, 0), Local(5, 30), 45m));
        Assert.Null(Problem([SixThirty], 45m, Local(5, 0), Local(5, 30), 50m));
    }

    [Fact]
    public void WithNoReadyTimes_NothingIsAProblem()
    {
        Assert.Null(Problem([], 45m, Local(5, 0), Local(5, 30), 20m));
        Assert.Null(Problem(null, 45m, Local(5, 0), Local(5, 30), 20m));
    }

    [Fact]
    public void WithNoReadyLevel_NothingIsAProblem()
    {
        Assert.Null(Problem([SixThirty], null, Local(5, 0), Local(5, 30), 20m));
    }

    [Theory]
    [InlineData("06:30", true)]
    [InlineData("23:59", true)]
    [InlineData("6:30", false)]
    [InlineData("24:00", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsTime_OnlyAcceptsHoursAndMinutes(string? text, bool expected)
    {
        Assert.Equal(expected, ReadyByRule.IsTime(text));
    }

    static string? Problem(List<string>? readyBy, decimal? readyAtLeast, DateTimeOffset startUtc, DateTimeOffset endUtc, decimal value)
    {
        return ReadyByRule.Problem(readyBy, readyAtLeast, startUtc, endUtc, value, Zone);
    }

    // A local time on Friday 6 November, or a later day when given, as UTC.
    static DateTimeOffset Local(int hour, int minute, int dayOffset = 0)
    {
        var local = new DateTime(2026, 11, 6 + dayOffset, hour, minute, 0);
        return TimeZoneInfo.ConvertTimeToUtc(local, Zone);
    }
}
