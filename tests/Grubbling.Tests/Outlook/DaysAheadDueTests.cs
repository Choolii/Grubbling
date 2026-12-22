using Grubbling.Outlook;
using Xunit;

namespace Grubbling.Tests.Outlook;

// The coming days are looked at once a day, again when a new day of prices is out, and an hour after a failed look.
public sealed class DaysAheadDueTests
{
    static readonly DateOnly Today = new(2026, 12, 4);
    static readonly DateTimeOffset Now = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void TheFirstLook_IsDue()
    {
        Assert.Equal("First look", DaysAheadDue.Reason(null, Today, Today, Now));
    }

    [Fact]
    public void ANewDay_IsDue()
    {
        Assert.Equal("New day", DaysAheadDue.Reason(Look(Today.AddDays(-1), Today), Today, Today, Now));
    }

    [Fact]
    public void TomorrowsPrices_AreDue()
    {
        Assert.Equal("New prices", DaysAheadDue.Reason(Look(Today, Today), Today, Today.AddDays(1), Now));
    }

    [Fact]
    public void TheSameDayAndPrices_AreNotDue()
    {
        Assert.Null(DaysAheadDue.Reason(Look(Today, Today), Today, Today, Now));
    }

    [Fact]
    public void AFailedLook_IsTriedAgain_AfterAnHour()
    {
        var failed = Look(Today, Today) with { FromAi = false, MadeAtUtc = Now.AddMinutes(-30) };
        Assert.Null(DaysAheadDue.Reason(failed, Today, Today, Now));

        failed = failed with { MadeAtUtc = Now.AddHours(-1) };
        Assert.Equal("Trying again", DaysAheadDue.Reason(failed, Today, Today, Now));
    }

    static DaysAhead Look(DateOnly day, DateOnly lastPriceDay)
    {
        return new DaysAhead(day, Now.AddHours(-2), "First look", "Summary", [], true, "m", lastPriceDay);
    }
}
