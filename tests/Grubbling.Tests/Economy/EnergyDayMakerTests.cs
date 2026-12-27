using Grubbling.Economy;
using Grubbling.HomeAssistant;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Economy;

// The energy of one day from a counter's history. The day is Thursday in Stockholm, which is 23:00 UTC on Wednesday.
public sealed class EnergyDayMakerTests
{
    static readonly DateTimeOffset DayStart = new(2026, 11, 4, 23, 0, 0, TimeSpan.Zero);
    static readonly DateTimeOffset DayEnd = DayStart.AddDays(1);

    [Fact]
    public void RisingCounter_GivesTheKwhOfEachHour_AndTheTotal()
    {
        // The counter is 2 kWh higher at 02:00 and 3 kWh higher at 05:00 than the hour before.
        var history = History(("10", At(-1)), ("12", At(2)), ("15", At(5)));

        var figures = EnergyDayMaker.Make(history, "kWh", DayStart, DayEnd, []);

        Assert.Equal(5m, figures!.Kwh);
    }

    // A 2 kW switch on from 01:30 to 03:00 used 3 kWh. It was already on before the day began, which is not counted.
    [Fact]
    public void ASwitch_IsEstimatedFromTheTimeItWasOn()
    {
        var history = History(("on", At(-2)), ("off", At(0)), ("on", At(1).AddMinutes(30)), ("off", At(3)));

        var figures = EnergyDayMaker.FromOnTime(history, 2m, DayStart, DayEnd, []);

        Assert.Equal(3m, figures!.Kwh);
    }

    [Fact]
    public void ASwitchThatWasNeverSeen_HasNoEstimate()
    {
        var history = History(("unavailable", At(1)));

        Assert.Null(EnergyDayMaker.FromOnTime(history, 2m, DayStart, DayEnd, []));
    }

    [Fact]
    public void CounterThatResets_CountsTheNewValueAsTheRise()
    {
        // At 03:00 the counter starts again from zero and reads 2, so that is the 2 kWh of that hour.
        var history = History(("90", At(-1)), ("92", At(1)), ("2", At(3)));

        var figures = EnergyDayMaker.Make(history, "kWh", DayStart, DayEnd, []);

        Assert.Equal(4m, figures!.Kwh);
    }

    [Fact]
    public void Wh_IsDividedByOneThousand()
    {
        var history = History(("1000", At(-1)), ("3000", At(2)));

        var figures = EnergyDayMaker.Make(history, "Wh", DayStart, DayEnd, []);

        Assert.Equal(2m, figures!.Kwh);
    }

    [Theory]
    [InlineData("W")]
    [InlineData(null)]
    public void AnUnknownUnit_IsNull(string? unit)
    {
        var history = History(("10", At(-1)), ("12", At(2)));

        Assert.Null(EnergyDayMaker.Make(history, unit, DayStart, DayEnd, []));
    }

    [Fact]
    public void FewerThanTwoNumericReadings_IsNull()
    {
        Assert.Null(EnergyDayMaker.Make([Reading("5", At(1))], "kWh", DayStart, DayEnd, []));
        Assert.Null(EnergyDayMaker.Make([], "kWh", DayStart, DayEnd, []));
    }

    // An unavailable state is no reading, so the rise is measured from the last number before it.
    [Fact]
    public void UnavailableStates_AreSkipped()
    {
        var history = History(("10", At(-1)), ("unavailable", At(1)), ("12", At(2)));

        var figures = EnergyDayMaker.Make(history, "kWh", DayStart, DayEnd, []);

        Assert.Equal(2m, figures!.Kwh);
    }

    // 2 kWh at 02:00 at a price of 1, and 3 kWh at 05:00 at a price of 4. The other hours have no energy and price 0.
    // The day's average price is 5 over 24 hours, so the same 5 kWh at the average cost 25/24.
    [Fact]
    public void WithPrices_CostIsEachHoursKwhTimesItsPrice_AndAverageCostIsTheDayAverage()
    {
        var history = History(("0", At(-1)), ("2", At(2)), ("5", At(5)));
        var prices = PriceFixtures.HourlySlots(DayStart, Hourly((2, 1m), (5, 4m)), 60);

        var figures = EnergyDayMaker.Make(history, "kWh", DayStart, DayEnd, prices);

        Assert.Equal(14m, figures!.Cost);
        Assert.Equal(1.04m, Math.Round(figures.AverageCost!.Value, 2));
    }

    [Fact]
    public void WithAGapInThePrices_CostAndAverageCostAreNull_ButKwhIsSet()
    {
        var history = History(("0", At(-1)), ("2", At(2)));
        var prices = PriceFixtures.HourlySlots(DayStart, Hourly(), 60).Where(slot => slot.StartUtc != At(10)).ToList();

        var figures = EnergyDayMaker.Make(history, "kWh", DayStart, DayEnd, prices);

        Assert.Equal(2m, figures!.Kwh);
        Assert.Null(figures.Cost);
        Assert.Null(figures.AverageCost);
    }

    static DateTimeOffset At(int hour)
    {
        return DayStart.AddHours(hour);
    }

    // Twenty-four prices of 0, with the hours given changed.
    static decimal[] Hourly(params (int Hour, decimal Price)[] changes)
    {
        var prices = new decimal[24];
        foreach (var (hour, price) in changes)
        {
            prices[hour] = price;
        }

        return prices;
    }

    static EntityState Reading(string state, DateTimeOffset changed)
    {
        return new EntityState { EntityId = "sensor.heat_pump_energy", State = state, LastChanged = changed };
    }

    static List<EntityState> History(params (string State, DateTimeOffset Changed)[] changes)
    {
        return changes.Select(change => Reading(change.State, change.Changed)).ToList();
    }
}
