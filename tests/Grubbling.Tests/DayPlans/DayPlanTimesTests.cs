using Grubbling.DayPlans;
using Xunit;

namespace Grubbling.Tests.DayPlans;

// How the AI's day and times are read, above all the midnight that closes a day.
public sealed class DayPlanTimesTests
{
    static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");

    // Midnight between 3 and 4 December in Stockholm, in UTC.
    static readonly DateTimeOffset Midnight = new(2026, 12, 3, 23, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("00:00")]
    [InlineData("24:00")]
    [InlineData("2026-12-04")]
    public void AnEndAtMidnight_ClosesTheDay(string end)
    {
        var span = DayPlanTimes.SpanOf("2026-12-03", "22:40", end, Zone);

        Assert.NotNull(span);
        Assert.Equal(new DateTimeOffset(2026, 12, 3, 21, 40, 0, TimeSpan.Zero), span.Value.Start);
        Assert.Equal(Midnight, span.Value.End);
    }

    [Theory]
    [InlineData("2026-12-03")]
    [InlineData("2026-12-05")]
    [InlineData("25:00")]
    [InlineData("tomorrow")]
    public void AnyOtherEnd_ThatIsNotATime_IsNotValid(string end)
    {
        Assert.Null(DayPlanTimes.SpanOf("2026-12-03", "22:40", end, Zone));
    }

    [Fact]
    public void AStepThatStartsAtMidnight_EndsLaterThatDay()
    {
        var span = DayPlanTimes.SpanOf("2026-12-04", "00:00", "06:00", Zone);

        Assert.NotNull(span);
        Assert.Equal(Midnight, span.Value.Start);
        Assert.Equal(new DateTimeOffset(2026, 12, 4, 5, 0, 0, TimeSpan.Zero), span.Value.End);
    }
}
