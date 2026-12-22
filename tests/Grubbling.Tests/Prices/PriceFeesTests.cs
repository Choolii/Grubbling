using Grubbling.HomeModel;
using Grubbling.Prices;
using Xunit;

namespace Grubbling.Tests.Prices;

// What the home pays per kWh. 2026-11-06 is a Friday, and Stockholm is one hour ahead of UTC.
public sealed class PriceFeesTests
{
    static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");
    static readonly EnergySettings Settings = new() { VatPercent = 25, FeePerKwh = 0.50m, DayFeePerKwh = 0.30m };

    [Fact]
    public void TheDefaults_LeaveThePriceAlone()
    {
        Assert.Equal(0.80m, PriceFees.Of(0.80m, At(6, 11), new EnergySettings(), Zone));
    }

    [Theory]
    [InlineData(6, 4, 1.50)] // 05:00 local, before the daytime fee.
    [InlineData(6, 5, 1.80)] // 06:00 local, the fee starts.
    [InlineData(6, 20, 1.80)] // 21:00 local, the last hour with it.
    [InlineData(6, 21, 1.50)] // 22:00 local, the fee is over.
    [InlineData(7, 11, 1.50)] // Saturday has no daytime fee.
    public void VatIsOnThePrice_AndTheDayFeeFollowsLocalWeekdayTime(int day, int hourUtc, decimal expected)
    {
        Assert.Equal(expected, PriceFees.Of(0.80m, At(day, hourUtc), Settings, Zone));
    }

    [Fact]
    public void ANegativePrice_KeepsItsSignBeforeTheFees()
    {
        Assert.Equal(0.25m, PriceFees.Of(-0.20m, At(7, 11), Settings, Zone));
    }

    static DateTimeOffset At(int day, int hour)
    {
        return new DateTimeOffset(2026, 11, day, hour, 0, 0, TimeSpan.Zero);
    }
}
