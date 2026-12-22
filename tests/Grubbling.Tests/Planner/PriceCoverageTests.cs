using Grubbling.Planner;
using Xunit;

namespace Grubbling.Tests.Planner;

public sealed class PriceCoverageTests
{
    static readonly DateTimeOffset Midnight = new(2026, 11, 6, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Covers_IsTrue_WhenTheSlotsLeaveNoGap()
    {
        var slots = new List<PriceSlot> { Hour(0), Hour(1), Hour(2) };

        Assert.True(PriceCoverage.Covers(slots, At(0), At(3)));
    }

    [Fact]
    public void Covers_IsTrue_WhenSlotsOverlap()
    {
        var slots = new List<PriceSlot> { Span(0, 2), Span(1, 3) };

        Assert.True(PriceCoverage.Covers(slots, At(0), At(3)));
    }

    [Fact]
    public void Covers_IsTrue_WhenTheSlotsAreListedOutOfOrder()
    {
        var slots = new List<PriceSlot> { Hour(2), Hour(0), Hour(1) };

        Assert.True(PriceCoverage.Covers(slots, At(0), At(3)));
    }

    [Fact]
    public void Covers_IsTrue_WhenSlotsReachBeyondTheWindow()
    {
        var slots = new List<PriceSlot> { Span(-1, 4) };

        Assert.True(PriceCoverage.Covers(slots, At(0), At(3)));
    }

    [Fact]
    public void Covers_IsFalse_WhenThereIsAGapInTheMiddle()
    {
        var slots = new List<PriceSlot> { Hour(0), Hour(2) };

        Assert.False(PriceCoverage.Covers(slots, At(0), At(3)));
    }

    [Fact]
    public void Covers_IsFalse_WhenThePricesEndBeforeTheWindow()
    {
        // Tomorrow's prices are missing: today's last hour ends before the window does.
        var slots = new List<PriceSlot> { Hour(0), Hour(1), Hour(2) };

        Assert.False(PriceCoverage.Covers(slots, At(0), At(4)));
    }

    [Fact]
    public void Covers_IsFalse_WhenTheLastSlotEndsOneMinuteShort()
    {
        var slots = new List<PriceSlot> { new(At(0), At(3).AddMinutes(-1), 0.5m) };

        Assert.False(PriceCoverage.Covers(slots, At(0), At(3)));
    }

    [Fact]
    public void Covers_IsFalse_WhenThePricesStartAfterTheWindowStarts()
    {
        var slots = new List<PriceSlot> { Span(1, 3) };

        Assert.False(PriceCoverage.Covers(slots, At(0), At(3)));
    }

    [Fact]
    public void Covers_IsFalse_WhenThereAreNoSlots()
    {
        Assert.False(PriceCoverage.Covers([], At(0), At(3)));
    }

    [Fact]
    public void Covers_IsTrue_WhenTheWindowIsEmpty()
    {
        Assert.True(PriceCoverage.Covers([], At(3), At(3)));
    }

    static DateTimeOffset At(int hour)
    {
        return Midnight.AddHours(hour);
    }

    static PriceSlot Hour(int hour)
    {
        return Span(hour, hour + 1);
    }

    static PriceSlot Span(int startHour, int endHour)
    {
        return new PriceSlot(At(startHour), At(endHour), 0.5m);
    }
}
