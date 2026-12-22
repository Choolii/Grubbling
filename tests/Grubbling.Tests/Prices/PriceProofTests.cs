using Grubbling.Planner;
using Grubbling.Prices;
using Xunit;
using static Grubbling.Tests.Fakes.PriceFixtures;

namespace Grubbling.Tests.Prices;

// The price checks of the proof: the prices must cover the day, not overlap, sit in a sane range, and agree with the sensor.
public sealed class PriceProofTests
{
    // Friday 11:00 in Stockholm, which is 10:00 UTC.
    static readonly DateTimeOffset NowUtc = new(2026, 11, 6, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void FindProblem_Passes_WhenTheDayIsCoveredAndThePriceNowMatchesTheSensor()
    {
        var prices = new PriceList(HourlySlots(FridayStartUtc, Enumerable.Repeat(0.5m, 96), 15), "SEK/kWh");

        var problem = PriceProof.FindProblem(prices, Sensor("{}", "0.50"), Stockholm, NowUtc, Friday);

        Assert.Null(problem);
    }

    [Fact]
    public void Preview_DescribesTheListAndMatchesTheSensor()
    {
        var prices = new PriceList(HourlySlots(FridayStartUtc, Enumerable.Repeat(0.5m, 96), 15), "SEK/kWh");

        var preview = PricePreview.Of(prices, Sensor("{}", "0.50"), NowUtc, "Quarter-hour prices.");

        Assert.Equal(96, preview.SlotCount);
        Assert.Equal(15, preview.SlotMinutes);
        Assert.Equal(FridayStartUtc.AddMinutes(95 * 15), preview.LastUtc);
        Assert.Equal(0.5m, preview.NowPrice);
        Assert.True(preview.Matches);
        Assert.Equal("SEK/kWh", preview.Unit);
    }

    [Fact]
    public void FindProblem_Refuses_WhenLessThanTwentyHoursOfTodayAreCovered()
    {
        var prices = new PriceList(HourlySlots(FridayStartUtc, Enumerable.Repeat(0.5m, 12), 60), "SEK/kWh");

        var problem = PriceProof.FindProblem(prices, Sensor("{}", "0.50"), Stockholm, NowUtc, Friday);

        Assert.Equal("it gives 12 hours of prices for today, and at least 20 are needed", problem);
    }

    [Fact]
    public void FindProblem_Refuses_WhenTwoPricesCoverTheSameTime()
    {
        var slots = HourlySlots(FridayStartUtc, Enumerable.Repeat(0.5m, 24), 60);
        slots.Add(new PriceSlot(FridayStartUtc.AddMinutes(30), FridayStartUtc.AddMinutes(90), 0.5m));
        var prices = new PriceList(slots.OrderBy(slot => slot.StartUtc).ToList(), "SEK/kWh");

        var problem = PriceProof.FindProblem(prices, Sensor("{}", "0.50"), Stockholm, NowUtc, Friday);

        Assert.Equal("two prices cover the same time", problem);
    }

    [Fact]
    public void FindProblem_Refuses_APriceOutsideTheLooseRange_AndNamesTheFactor()
    {
        // Nonsense, such as a price in the tens of thousands, is refused whatever the sensor says.
        var prices = new PriceList(HourlySlots(FridayStartUtc, Enumerable.Repeat(20000m, 24), 60), "SEK/kWh");

        var problem = PriceProof.FindProblem(prices, Sensor("{}", "0.90"), Stockholm, NowUtc, Friday);

        Assert.Contains("outside -1000 to 10000 per kWh, so the Factor may be wrong", problem);
    }

    [Fact]
    public void FindProblem_Passes_ForASensorInOre()
    {
        // A sensor that shows ore reads 239 where the price is 2.39 SEK. The range must not refuse it.
        var prices = new PriceList(HourlySlots(FridayStartUtc, Enumerable.Repeat(239m, 24), 60), "öre/kWh");

        var problem = PriceProof.FindProblem(prices, Sensor("{}", "239"), Stockholm, NowUtc, Friday);

        Assert.Null(problem);
    }

    [Fact]
    public void FindProblem_Refuses_WhenTheSensorSaysAboutAThousandTimesLess_AsAFactorMistake()
    {
        // Both numbers are inside the range, but the list is about a thousand times the sensor, so the factor is wrong.
        var prices = new PriceList(HourlySlots(FridayStartUtc, Enumerable.Repeat(90m, 24), 60), "SEK/kWh");

        var problem = PriceProof.FindProblem(prices, Sensor("{}", "0.09"), Stockholm, NowUtc, Friday);

        Assert.Contains("about 1000 times as much", problem);
    }

    // The sensor changed at 10:00 and has not updated since. Its number is the price from then, not from 11:00.
    [Fact]
    public void FindProblem_Passes_WhenTheSensorShowsThePriceFromWhenItLastChanged()
    {
        var prices = new PriceList(HourlySlots(FridayStartUtc, [.. Enumerable.Repeat(0.5m, 10), 0.8m, .. Enumerable.Repeat(0.5m, 13)], 60), "SEK/kWh");
        var sensor = Sensor("{}", "0.80") with { LastChanged = NowUtc.AddHours(-1) };

        var problem = PriceProof.FindProblem(prices, sensor, Stockholm, NowUtc, Friday);

        Assert.Null(problem);
    }

    [Fact]
    public void FindProblem_Refuses_WhenThePriceNowDoesNotMatchTheSensor()
    {
        var prices = new PriceList(HourlySlots(FridayStartUtc, Enumerable.Repeat(0.5m, 24), 60), "SEK/kWh");

        var problem = PriceProof.FindProblem(prices, Sensor("{}", "0.90"), Stockholm, NowUtc, Friday);

        Assert.Equal("the sensor says 0.90 but the price for the current time is 0.5", problem);
    }

    [Fact]
    public void FindProblem_Refuses_WhenTheListHasNoPriceForNow_AndTheSensorHasANumber()
    {
        // Twenty hours of prices, with the hour from 11:00 to 12:00 left out.
        var slots = HourlySlots(FridayStartUtc, Enumerable.Repeat(0.5m, 11), 60)
            .Concat(HourlySlots(FridayStartUtc.AddHours(12), Enumerable.Repeat(0.5m, 9), 60))
            .ToList();
        var prices = new PriceList(slots, "SEK/kWh");

        var problem = PriceProof.FindProblem(prices, Sensor("{}", "0.50"), Stockholm, NowUtc, Friday);

        Assert.Equal("there is no price for the current time, but the sensor has a number", problem);
    }

    [Fact]
    public void FindProblem_Passes_WhenTheSensorHasNoNumber_SoThereIsNothingToCompare()
    {
        var prices = new PriceList(HourlySlots(FridayStartUtc, Enumerable.Repeat(0.5m, 24), 60), "SEK/kWh");

        var problem = PriceProof.FindProblem(prices, Sensor("{}", "unavailable"), Stockholm, NowUtc, Friday);

        Assert.Null(problem);
    }

    [Fact]
    public void Matches_AllowsHalfTheLastShownDecimal()
    {
        // The sensor shows two decimals, so half of the last one is 0.005.
        Assert.True(PriceProof.Matches("0.50", 0.50m, 0.504m));
        Assert.False(PriceProof.Matches("0.50", 0.50m, 0.52m));
    }

    [Fact]
    public void Matches_AcceptsAStateRoundedToOneDecimal()
    {
        // A state of 0.9 shows one decimal, so 0.94 is within the rounding and 0.96 is not.
        Assert.True(PriceProof.Matches("0.9", 0.9m, 0.94m));
        Assert.False(PriceProof.Matches("0.9", 0.9m, 0.96m));
    }

    [Fact]
    public void Matches_AllowsOnePercentOfALargeState()
    {
        // 239 shows no decimals, so the rounding is half a unit, but one percent (2.39) is the wider allowance.
        Assert.True(PriceProof.Matches("239", 239m, 241.3m));
        Assert.False(PriceProof.Matches("239", 239m, 241.5m));
    }
}
