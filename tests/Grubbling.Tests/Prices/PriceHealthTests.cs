using Grubbling.Planner;
using Grubbling.Prices;
using Xunit;
using static Grubbling.Tests.Fakes.PriceFixtures;

namespace Grubbling.Tests.Prices;

// The broken check, which only asks whether today has prices. The sensor's own number is not part of it.
public sealed class PriceHealthTests
{
    // Friday 11:00 in Stockholm is 10:00 UTC.
    static readonly DateTimeOffset NowUtc = new(2026, 11, 6, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void BrokenReason_IsNull_WhenTodayHasPrices()
    {
        var prices = new PriceList(HourlySlots(FridayStartUtc, Enumerable.Repeat(0.5m, 24), 60), "SEK/kWh");

        Assert.Null(PriceSelfHealer.BrokenReason(prices, Stockholm, NowUtc));
    }

    [Fact]
    public void BrokenReason_IsNull_WithinTheHourAfterMidnight_WhenTodayIsStillEmpty()
    {
        // 00:30 in Stockholm. Today's prices may still be on their way.
        var empty = new PriceList([], "SEK/kWh");

        Assert.Null(PriceSelfHealer.BrokenReason(empty, Stockholm, FridayStartUtc.AddMinutes(30)));
    }

    [Fact]
    public void BrokenReason_Reports_NoPricesForToday_AfterTheHourAfterMidnight()
    {
        // 01:30 in Stockholm, and still nothing for today.
        var empty = new PriceList([], "SEK/kWh");

        var reason = PriceSelfHealer.BrokenReason(empty, Stockholm, FridayStartUtc.AddMinutes(90));

        Assert.Equal("there are no prices for today", reason);
    }

    [Fact]
    public void IsWaiting_IsTrue_ForAnUnavailableOrUnknownSensor()
    {
        Assert.True(PriceSelfHealer.IsWaiting(Sensor("{}", "unavailable")));
        Assert.True(PriceSelfHealer.IsWaiting(Sensor("{}", "unknown")));
        Assert.False(PriceSelfHealer.IsWaiting(Sensor("{}", "0.50")));
    }
}
