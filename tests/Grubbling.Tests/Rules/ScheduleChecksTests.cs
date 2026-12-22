using Grubbling.Rules;
using Xunit;

namespace Grubbling.Tests.Rules;

public sealed class ScheduleChecksTests
{
    [Theory]
    [InlineData("00:00")]
    [InlineData("06:30")]
    [InlineData("23:59")]
    public void IsClockTime_AcceptsHHmm(string text)
    {
        Assert.True(ScheduleChecks.IsClockTime(text));
    }

    [Theory]
    [InlineData("6:30")]
    [InlineData("24:00")]
    [InlineData("06:60")]
    [InlineData("0630")]
    [InlineData("06:30:00")]
    [InlineData("")]
    public void IsClockTime_RejectsAnythingElse(string text)
    {
        Assert.False(ScheduleChecks.IsClockTime(text));
    }

    [Fact]
    public void IsClockTime_RejectsNull()
    {
        Assert.False(ScheduleChecks.IsClockTime(null));
    }

    [Theory]
    [InlineData("06:30", 6, 30)]
    [InlineData("23:59", 23, 59)]
    public void ParseClock_ReadsHoursAndMinutes(string text, int hour, int minute)
    {
        Assert.Equal(new TimeOnly(hour, minute), ScheduleChecks.ParseClock(text));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("6:30")]
    [InlineData("24:00")]
    [InlineData("noon")]
    public void ParseClock_ReturnsNull_ForAnythingThatIsNotHHmm(string? text)
    {
        Assert.Null(ScheduleChecks.ParseClock(text));
    }
}
