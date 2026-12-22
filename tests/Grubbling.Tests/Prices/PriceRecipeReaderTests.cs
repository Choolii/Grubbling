using Grubbling.Planner;
using Grubbling.Prices;
using Grubbling.Tests.Fakes;
using Xunit;
using static Grubbling.Tests.Fakes.PriceFixtures;

namespace Grubbling.Tests.Prices;

// The default recipe is today's format, so these tests are the old PriceReader tests, now read through the default recipe.
// They also check the parts every recipe shares: the factor, the unit, and local times without an offset.
public sealed class PriceRecipeReaderTests
{
    // 2026-11-06 00:00 in Stockholm is 2026-11-05 23:00 UTC.
    static readonly DateTimeOffset TodayStartUtc = FridayStartUtc;

    [Fact]
    public void Read_ReadsHourlySlotsFromTodayAndTomorrow()
    {
        var sensor = Sensor("""
            {
              "raw_today": [
                { "start": "2026-11-06T00:00:00+01:00", "end": "2026-11-06T01:00:00+01:00", "value": 0.42 },
                { "start": "2026-11-06T01:00:00+01:00", "end": "2026-11-06T02:00:00+01:00", "value": 0.37 }
              ],
              "raw_tomorrow": [
                { "start": "2026-11-07T00:00:00+01:00", "end": "2026-11-07T01:00:00+01:00", "value": 1.10 }
              ]
            }
            """);

        var prices = Read(PriceRecipe.Default(), sensor);

        Assert.Equal(3, prices.Slots.Count);
        Assert.Equal(new PriceSlot(TodayStartUtc, TodayStartUtc.AddHours(1), 0.42m), prices.Slots[0]);
        Assert.Equal(new PriceSlot(TodayStartUtc.AddHours(1), TodayStartUtc.AddHours(2), 0.37m), prices.Slots[1]);
        Assert.Equal(new PriceSlot(TodayStartUtc.AddHours(24), TodayStartUtc.AddHours(25), 1.10m), prices.Slots[2]);
    }

    [Fact]
    public void Read_ReadsQuarterHourSlots()
    {
        var sensor = Sensor("""
            {
              "raw_today": [
                { "start": "2026-11-06T00:00:00+01:00", "end": "2026-11-06T00:15:00+01:00", "value": 0.1 },
                { "start": "2026-11-06T00:15:00+01:00", "end": "2026-11-06T00:30:00+01:00", "value": 0.2 }
              ]
            }
            """);

        var prices = Read(PriceRecipe.Default(), sensor);

        Assert.Equal(2, prices.Slots.Count);
        Assert.Equal(TodayStartUtc.AddMinutes(15), prices.Slots[1].StartUtc);
        Assert.Equal(TodayStartUtc.AddMinutes(30), prices.Slots[1].EndUtc);
    }

    [Fact]
    public void Read_StoresTimesInUtc()
    {
        var sensor = Sensor("""
            { "raw_today": [ { "start": "2026-11-06T00:00:00+01:00", "end": "2026-11-06T01:00:00+01:00", "value": 0.5 } ] }
            """);

        var slot = Assert.Single(Read(PriceRecipe.Default(), sensor).Slots);

        Assert.Equal(TimeSpan.Zero, slot.StartUtc.Offset);
        Assert.Equal(TodayStartUtc, slot.StartUtc);
    }

    [Fact]
    public void Read_ReturnsOnlyToday_WhenTomorrowIsEmptyBeforeThePricesAreOut()
    {
        var sensor = Sensor("""
            {
              "raw_today": [ { "start": "2026-11-06T00:00:00+01:00", "end": "2026-11-06T01:00:00+01:00", "value": 0.5 } ],
              "raw_tomorrow": []
            }
            """);

        var prices = Read(PriceRecipe.Default(), sensor);

        Assert.Single(prices.Slots);
    }

    [Fact]
    public void Read_SkipsEntriesWithANullValue()
    {
        var sensor = Sensor("""
            {
              "raw_today": [
                { "start": "2026-11-06T00:00:00+01:00", "end": "2026-11-06T01:00:00+01:00", "value": null },
                { "start": "2026-11-06T01:00:00+01:00", "end": "2026-11-06T02:00:00+01:00", "value": 0.3 }
              ]
            }
            """);

        var slot = Assert.Single(Read(PriceRecipe.Default(), sensor).Slots);
        Assert.Equal(0.3m, slot.Price);
    }

    [Fact]
    public void Read_SkipsBadEntries_AndKeepsTheGoodOnes()
    {
        var sensor = Sensor("""
            {
              "raw_today": [
                "not an object",
                42,
                null,
                { "end": "2026-11-06T01:00:00+01:00", "value": 0.1 },
                { "start": "2026-11-06T00:00:00+01:00", "value": 0.1 },
                { "start": "2026-11-06T00:00:00+01:00", "end": "2026-11-06T01:00:00+01:00" },
                { "start": "tomorrow sometime", "end": "2026-11-06T01:00:00+01:00", "value": 0.1 },
                { "start": "2026-11-06T02:00:00+01:00", "end": "2026-11-06T01:00:00+01:00", "value": 0.1 },
                { "start": "2026-11-06T03:00:00+01:00", "end": "2026-11-06T04:00:00+01:00", "value": "0.1" },
                { "start": "2026-11-06T05:00:00+01:00", "end": "2026-11-06T06:00:00+01:00", "value": 0.7 }
              ]
            }
            """);

        var slot = Assert.Single(Read(PriceRecipe.Default(), sensor).Slots);
        Assert.Equal(0.7m, slot.Price);
    }

    [Fact]
    public void Read_ReturnsNoSlots_WhenTheAttributesAreMissingOrNotLists()
    {
        var sensor = Sensor("""
            { "raw_today": "nope", "raw_tomorrow": { "start": "2026-11-07T00:00:00+01:00" } }
            """);

        Assert.Empty(Read(PriceRecipe.Default(), sensor).Slots);
    }

    [Fact]
    public void Read_ReturnsNoSlots_WhenThereAreNoAttributes()
    {
        var prices = Read(PriceRecipe.Default(), Sensor("{}"));

        Assert.Empty(prices.Slots);
        Assert.Null(prices.Unit);
    }

    [Fact]
    public void Read_SortsSlotsByStart()
    {
        var sensor = Sensor("""
            {
              "raw_today": [
                { "start": "2026-11-06T02:00:00+01:00", "end": "2026-11-06T03:00:00+01:00", "value": 0.2 },
                { "start": "2026-11-06T00:00:00+01:00", "end": "2026-11-06T01:00:00+01:00", "value": 0.1 },
                { "start": "2026-11-06T01:00:00+01:00", "end": "2026-11-06T02:00:00+01:00", "value": 0.3 }
              ]
            }
            """);

        var prices = Read(PriceRecipe.Default(), sensor);

        Assert.Equal([0.1m, 0.3m, 0.2m], prices.Slots.Select(slot => slot.Price));
    }

    [Fact]
    public void Read_KeepsTheFirstSlotWhenTwoStartAtTheSameTime()
    {
        // Today's list is read first, so its price wins over a repeat in tomorrow's list.
        var sensor = Sensor("""
            {
              "raw_today": [ { "start": "2026-11-06T00:00:00+01:00", "end": "2026-11-06T01:00:00+01:00", "value": 0.5 } ],
              "raw_tomorrow": [ { "start": "2026-11-06T00:00:00+01:00", "end": "2026-11-06T01:00:00+01:00", "value": 0.9 } ]
            }
            """);

        var slot = Assert.Single(Read(PriceRecipe.Default(), sensor).Slots);
        Assert.Equal(0.5m, slot.Price);
    }

    [Fact]
    public void Read_UsesUnitOfMeasurement_ThenCurrency_WhenTheRecipeNamesNoUnit()
    {
        var withUnit = Sensor("""{ "unit_of_measurement": "SEK/kWh", "currency": "EUR" }""");
        var withCurrencyOnly = Sensor("""{ "currency": "SEK" }""");
        var withNothing = Sensor("""{ "unit_of_measurement": "  " }""");

        Assert.Equal("SEK/kWh", Read(PriceRecipe.Default(), withUnit).Unit);
        Assert.Equal("SEK", Read(PriceRecipe.Default(), withCurrencyOnly).Unit);
        Assert.Null(Read(PriceRecipe.Default(), withNothing).Unit);
    }

    [Fact]
    public void Read_UsesTheRecipesUnit_WhenItNamesOne()
    {
        var recipe = PriceRecipe.Default();
        recipe.Unit = "EUR/kWh";

        var prices = Read(recipe, Sensor("""{ "unit_of_measurement": "SEK/kWh" }"""));

        Assert.Equal("EUR/kWh", prices.Unit);
    }

    [Fact]
    public void Read_MultipliesEachPriceByTheFactor()
    {
        var recipe = PriceRecipe.Default();
        recipe.Factor = 0.001m;
        var sensor = Sensor("""
            {
              "raw_today": [ { "start": "2026-11-06T00:00:00+01:00", "end": "2026-11-06T01:00:00+01:00", "value": 900 } ]
            }
            """);

        var slot = Assert.Single(Read(recipe, sensor).Slots);

        Assert.Equal(0.9m, slot.Price);
    }

    [Fact]
    public void Read_ReadsTimesWithoutAnOffset_AsLocalTimesInTheHomesZone()
    {
        // 00:00 with no offset is midnight in Stockholm, which is 23:00 UTC the day before.
        var sensor = Sensor("""
            {
              "raw_today": [ { "start": "2026-11-06T00:00:00", "end": "2026-11-06T01:00:00", "value": 0.5 } ]
            }
            """);

        var slot = Assert.Single(Read(PriceRecipe.Default(), sensor).Slots);

        Assert.Equal(TodayStartUtc, slot.StartUtc);
        Assert.Equal(TodayStartUtc.AddHours(1), slot.EndUtc);
    }

    [Fact]
    public void Read_ReturnsNoSlots_ForAShapeItDoesNotKnow()
    {
        var recipe = PriceRecipe.Default();
        recipe.Shape = "somethingNew";

        var prices = Read(recipe, Sensor("""{ "raw_today": [ { "start": "2026-11-06T00:00:00+01:00", "end": "2026-11-06T01:00:00+01:00", "value": 0.5 } ] }"""));

        Assert.Empty(prices.Slots);
    }
}
