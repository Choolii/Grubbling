using Grubbling.Planner;
using Xunit;

namespace Grubbling.Tests.Planner;

public sealed class CheapestTimeTests
{
    // Midnight UTC on the day the tests are about. Hours are counted from here.
    static readonly DateTimeOffset Midnight = new(2026, 11, 6, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Pick_TakesTheCheapestHours()
    {
        var slots = new List<PriceSlot>
        {
            Hour(0, 0.5m),
            Hour(1, 0.1m),
            Hour(2, 0.9m),
            Hour(3, 0.2m)
        };

        var blocks = CheapestTime.Pick(slots, At(0), At(4), TimeSpan.FromHours(2));

        Assert.Equal([Block(1, 2), Block(3, 4)], blocks);
    }

    [Fact]
    public void Pick_CutsTheLastHourShort_ButKeepsItsStart()
    {
        var slots = new List<PriceSlot>
        {
            Hour(0, 0.1m),
            Hour(1, 0.2m),
            Hour(2, 0.3m)
        };

        var blocks = CheapestTime.Pick(slots, At(0), At(3), TimeSpan.FromMinutes(90));

        // The first hour is whole. The second hour is taken for half an hour, from its start, and joins the first.
        Assert.Equal([new TimeBlock(At(0), At(1, 30))], blocks);
    }

    [Fact]
    public void Pick_KeepsSeparateRunsApart()
    {
        var slots = new List<PriceSlot>
        {
            Hour(0, 0.1m),
            Hour(1, 0.5m),
            Hour(2, 0.2m)
        };

        var blocks = CheapestTime.Pick(slots, At(0), At(3), TimeSpan.FromMinutes(90));

        Assert.Equal([new TimeBlock(At(0), At(1)), new TimeBlock(At(2), At(2, 30))], blocks);
    }

    [Fact]
    public void Pick_BreaksPriceTiesByTheEarlierStart()
    {
        var slots = new List<PriceSlot>
        {
            Hour(9, 0.5m),
            Hour(8, 0.5m),
            Hour(10, 0.9m)
        };

        var blocks = CheapestTime.Pick(slots, At(8), At(11), TimeSpan.FromHours(1));

        Assert.Equal([Block(8, 9)], blocks);
    }

    [Fact]
    public void Pick_WorksWithQuarterHourSlots()
    {
        var slots = new List<PriceSlot>
        {
            Quarter(0, 0, 0.3m),
            Quarter(0, 15, 0.1m),
            Quarter(0, 30, 0.2m),
            Quarter(0, 45, 0.4m)
        };

        var blocks = CheapestTime.Pick(slots, At(0), At(1), TimeSpan.FromMinutes(30));

        // The two cheapest quarters are next to each other, so they make one 30 minute block.
        Assert.Equal([new TimeBlock(At(0, 15), At(0, 45))], blocks);
    }

    [Fact]
    public void Pick_TotalIsExactlyTheNeed_WhenTheWindowHasEnoughTime()
    {
        var slots = new List<PriceSlot>
        {
            Hour(0, 0.3m),
            Hour(1, 0.1m),
            Hour(2, 0.2m),
            Hour(3, 0.4m)
        };
        var need = TimeSpan.FromMinutes(165);

        var blocks = CheapestTime.Pick(slots, At(0), At(4), need);

        Assert.Equal(need.Ticks, blocks.Sum(block => (block.EndUtc - block.StartUtc).Ticks));
    }

    [Fact]
    public void Pick_TakesAllThePricedTime_WhenTheNeedIsMoreThanTheWindowHas()
    {
        var slots = new List<PriceSlot>
        {
            Hour(0, 0.1m),
            Hour(1, 0.2m)
        };

        var blocks = CheapestTime.Pick(slots, At(0), At(2), TimeSpan.FromHours(5));

        Assert.Equal([Block(0, 2)], blocks);
    }

    [Fact]
    public void Pick_OnlyUsesTheTimeInsideTheWindow()
    {
        // The 23:00 hour is cheap, but only its last hour falls inside the window, which starts at midnight.
        var slots = new List<PriceSlot>
        {
            new(At(-1), At(1), 0.1m),
            Hour(1, 0.5m)
        };

        var blocks = CheapestTime.Pick(slots, At(0), At(2), TimeSpan.FromHours(1));

        Assert.Equal([Block(0, 1)], blocks);
    }

    [Fact]
    public void Pick_ReturnsBlocksSortedByStart_EvenWhenTheCheapestIsLast()
    {
        var slots = new List<PriceSlot>
        {
            Hour(3, 0.1m),
            Hour(0, 0.2m),
            Hour(1, 0.9m),
            Hour(2, 0.9m)
        };

        var blocks = CheapestTime.Pick(slots, At(0), At(4), TimeSpan.FromHours(2));

        Assert.Equal([Block(0, 1), Block(3, 4)], blocks);
    }

    [Fact]
    public void Pick_ReturnsNothing_WhenTheNeedIsZero()
    {
        var slots = new List<PriceSlot> { Hour(0, 0.1m) };

        var blocks = CheapestTime.Pick(slots, At(0), At(1), TimeSpan.Zero);

        Assert.Empty(blocks);
    }

    [Fact]
    public void Pick_ReturnsNothing_WhenNoSlotIsInsideTheWindow()
    {
        var slots = new List<PriceSlot> { Hour(5, 0.1m) };

        var blocks = CheapestTime.Pick(slots, At(0), At(3), TimeSpan.FromHours(1));

        Assert.Empty(blocks);
    }

    [Fact]
    public void Pick_ReturnsNothing_WhenThereAreNoSlots()
    {
        var blocks = CheapestTime.Pick([], At(0), At(3), TimeSpan.FromHours(1));

        Assert.Empty(blocks);
    }

    [Fact]
    public void Pick_KeepsOneRun_WhenASplitSavesLessThanTenPercent()
    {
        // The two cheapest hours, 0 and 2, cost 1.20 split. One run of hours 0 and 1 costs 1.30. The split saves 0.10,
        // which is less than 10% of 1.30, so the run is kept.
        var slots = new List<PriceSlot>
        {
            Hour(0, 0.60m),
            Hour(1, 0.70m),
            Hour(2, 0.60m),
            Hour(3, 1.00m)
        };

        var blocks = CheapestTime.Pick(slots, At(0), At(4), TimeSpan.FromHours(2));

        Assert.Equal([Block(0, 2)], blocks);
    }

    [Fact]
    public void Pick_SplitsTheRun_WhenASplitSavesMoreThanTenPercent()
    {
        // The two cheapest hours, 0 and 2, cost 0.20 split. Any single run costs at least 1.10. The split saves far more
        // than 10%, so it is used.
        var slots = new List<PriceSlot>
        {
            Hour(0, 0.10m),
            Hour(1, 1.00m),
            Hour(2, 0.10m),
            Hour(3, 1.00m)
        };

        var blocks = CheapestTime.Pick(slots, At(0), At(4), TimeSpan.FromHours(2));

        Assert.Equal([Block(0, 1), Block(2, 3)], blocks);
    }

    [Fact]
    public void Pick_UsesTheSplit_WhenNoSingleRunIsLongEnough()
    {
        // Each priced stretch is one hour long, with a gap at hour 2. No single run of two hours fits, so the split is
        // the only way to get the two hours.
        var slots = new List<PriceSlot>
        {
            Hour(1, 0.10m),
            Hour(3, 0.10m)
        };

        var blocks = CheapestTime.Pick(slots, At(0), At(4), TimeSpan.FromHours(2));

        Assert.Equal([Block(1, 2), Block(3, 4)], blocks);
    }

    [Fact]
    public void Pick_WithNegativePrices_KeepsOneRun_WhenASplitSavesLessThanTenPercentOfItsSize()
    {
        // The two cheapest hours, 0 and 2, cost -0.50 split. One run of hours 0 and 1 costs -0.49. The split saves 0.01,
        // which is less than 10% of the run's size, 0.049, so the run is kept.
        var slots = new List<PriceSlot>
        {
            Hour(0, -0.30m),
            Hour(1, -0.19m),
            Hour(2, -0.20m),
            Hour(3, 0.50m)
        };

        var blocks = CheapestTime.Pick(slots, At(0), At(4), TimeSpan.FromHours(2));

        Assert.Equal([Block(0, 2)], blocks);
    }

    [Fact]
    public void Pick_WhenTheRunCostsNothing_AnyCheaperSplitWins()
    {
        // One run of hours 0 and 1 costs exactly 0. The split of hours 0 and 3 costs -0.10, which is cheaper, so it wins
        // even though 10% of zero is zero.
        var slots = new List<PriceSlot>
        {
            Hour(0, -0.05m),
            Hour(1, 0.05m),
            Hour(2, 0.05m),
            Hour(3, -0.05m)
        };

        var blocks = CheapestTime.Pick(slots, At(0), At(4), TimeSpan.FromHours(2));

        Assert.Equal([Block(0, 1), Block(3, 4)], blocks);
    }

    [Fact]
    public void Pick_WithFlatPrices_TheEarliestRunWins()
    {
        // The price is the same everywhere, so every run of 1.1 hours costs the same. Hour 1 has no price, so the split
        // is two pieces and the runs are compared. The earliest run must win the tie.
        var slots = new List<PriceSlot>
        {
            Hour(0, 0.50m),
            Hour(2, 0.50m),
            Hour(3, 0.50m)
        };

        var blocks = CheapestTime.Pick(slots, At(0), At(4), TimeSpan.FromHours(1.1));

        Assert.Equal([new TimeBlock(At(2), At(3, 6))], blocks);
    }

    [Fact]
    public void PickOneRun_IgnoresASplitThatSavesALot_AndTakesTheCheapestSingleRun()
    {
        // The two cheapest hours, 0 and 2, cost 0.20 split, so the split saves far more than 10% of the best single run,
        // which is hours 2 and 3 at 0.60. A OneRun device is never split, so the single run is taken.
        var slots = new List<PriceSlot>
        {
            Hour(0, 0.10m),
            Hour(1, 1.00m),
            Hour(2, 0.10m),
            Hour(3, 0.50m)
        };

        Assert.Equal([Block(0, 1), Block(2, 3)], CheapestTime.Pick(slots, At(0), At(4), TimeSpan.FromHours(2)));
        Assert.Equal([Block(2, 4)], CheapestTime.PickOneRun(slots, At(0), At(4), TimeSpan.FromHours(2)));
    }

    [Fact]
    public void PickOneRun_ReturnsNothing_WhenNoUnbrokenRunFits()
    {
        // Each priced stretch is one hour long, so no single run of two hours fits.
        var slots = new List<PriceSlot>
        {
            Hour(1, 0.10m),
            Hour(3, 0.10m)
        };

        Assert.Empty(CheapestTime.PickOneRun(slots, At(0), At(4), TimeSpan.FromHours(2)));
    }

    static DateTimeOffset At(int hour, int minute = 0)
    {
        return Midnight.AddHours(hour).AddMinutes(minute);
    }

    static PriceSlot Hour(int hour, decimal price)
    {
        return new PriceSlot(At(hour), At(hour + 1), price);
    }

    static PriceSlot Quarter(int hour, int minute, decimal price)
    {
        return new PriceSlot(At(hour, minute), At(hour, minute + 15), price);
    }

    static TimeBlock Block(int startHour, int endHour)
    {
        return new TimeBlock(At(startHour), At(endHour));
    }
}
