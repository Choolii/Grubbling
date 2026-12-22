using Grubbling.Prices;
using Xunit;
using static Grubbling.Tests.Fakes.PriceFixtures;

namespace Grubbling.Tests.Prices;

// The object-list shape with the layouts of other integrations. Each one is only different field names, so the same
// reader reads all of them, and no integration needs its own code.
public sealed class ObjectListReaderTests
{
    [Fact]
    public void Read_ReadsEntsoePrices_WithoutAnEndField_OneHourEach()
    {
        // ENTSO-e: prices_today holds a time and a price. Each price lasts one hour.
        var recipe = ListRecipe(ListPart("prices_today", "time", null, "price", slotMinutes: 60));
        var sensor = Sensor("""
            {
              "prices_today": [
                { "time": "2026-11-06T00:00:00+01:00", "price": 0.52 },
                { "time": "2026-11-06T01:00:00+01:00", "price": 0.48 }
              ]
            }
            """);

        var prices = Read(recipe, sensor);

        Assert.Equal(2, prices.Slots.Count);
        Assert.Equal(FridayStartUtc.AddHours(1), prices.Slots[1].StartUtc);
        Assert.Equal(FridayStartUtc.AddHours(2), prices.Slots[1].EndUtc);
        Assert.Equal(0.48m, prices.Slots[1].Price);
    }

    [Fact]
    public void Read_ReadsAmberForecasts_WithItsOwnFieldNames()
    {
        // Amber: forecasts holds start_time, end_time and per_kwh.
        var recipe = ListRecipe(ListPart("forecasts", "start_time", "end_time", "per_kwh"));
        var sensor = Sensor("""
            {
              "forecasts": [
                { "start_time": "2026-11-06T00:00:00+01:00", "end_time": "2026-11-06T00:30:00+01:00", "per_kwh": 1.25 }
              ]
            }
            """);

        var slot = Assert.Single(Read(recipe, sensor).Slots);

        Assert.Equal(FridayStartUtc.AddMinutes(30), slot.EndUtc);
        Assert.Equal(1.25m, slot.Price);
    }

    [Fact]
    public void Read_ReadsEnergiDataServiceHours_OneHourEach()
    {
        // Energi Data Service: raw_today holds an hour and a price, with no end.
        var recipe = ListRecipe(ListPart("raw_today", "hour", null, "price", slotMinutes: 60));
        var sensor = Sensor("""
            {
              "raw_today": [ { "hour": "2026-11-06T06:00:00+01:00", "price": 0.9 } ]
            }
            """);

        var slot = Assert.Single(Read(recipe, sensor).Slots);

        Assert.Equal(FridayStartUtc.AddHours(6), slot.StartUtc);
        Assert.Equal(FridayStartUtc.AddHours(7), slot.EndUtc);
    }

    [Fact]
    public void Read_SkipsAnEntryWithoutAnEndField_WhenNoSlotLengthIsGiven()
    {
        // With no end field and no slot length, the slot has no end. Such an entry cannot be used.
        var recipe = ListRecipe(ListPart("raw_today", "start", null, "value", slotMinutes: 0));
        var sensor = Sensor("""
            { "raw_today": [ { "start": "2026-11-06T00:00:00+01:00", "value": 0.5 } ] }
            """);

        Assert.Empty(Read(recipe, sensor).Slots);
    }

    [Fact]
    public void Read_ReadsSeveralListsInOrder_TodayFirst()
    {
        var recipe = ListRecipe(
            ListPart("day_one", "start", "end", "value"),
            ListPart("day_two", "start", "end", "value"));
        var sensor = Sensor("""
            {
              "day_one": [ { "start": "2026-11-06T00:00:00+01:00", "end": "2026-11-06T01:00:00+01:00", "value": 0.5 } ],
              "day_two": [ { "start": "2026-11-06T00:00:00+01:00", "end": "2026-11-06T01:00:00+01:00", "value": 0.9 } ]
            }
            """);

        var slot = Assert.Single(Read(recipe, sensor).Slots);

        Assert.Equal(0.5m, slot.Price);
    }

    [Fact]
    public void Read_ReadsTheRepeatedLocalHourOnce_OnTheDayTheClocksGoBack()
    {
        // With local times and no offset, 02:00 appears twice on the night the clocks go back. Both read as the first
        // (summer time) occurrence, so the second one starts at the same moment and is dropped. This is a documented limit:
        // the day has 24 slots, and the hour that repeats has a single slot.
        var entries = new List<string>();
        for (var hour = 0; hour < 24; hour++)
        {
            entries.Add($"{{ \"start\": \"2026-10-25T{hour:00}:00:00\", \"value\": 0.5 }}");
            if (hour == 2)
            {
                entries.Add("{ \"start\": \"2026-10-25T02:00:00\", \"value\": 0.7 }");
            }
        }

        var recipe = ListRecipe(ListPart("raw_today", "start", null, "value", slotMinutes: 60));
        var sensor = Sensor("{ \"raw_today\": [" + string.Join(",", entries) + "] }");

        var prices = Read(recipe, sensor, new DateOnly(2026, 10, 25));

        Assert.Equal(24, prices.Slots.Count);
        // 02:00 summer time is 00:00 UTC, and the first entry for that hour keeps the slot.
        var twoAm = Assert.Single(prices.Slots, slot => slot.StartUtc == new DateTimeOffset(2026, 10, 25, 0, 0, 0, TimeSpan.Zero));
        Assert.Equal(0.5m, twoAm.Price);
        // 03:00 local is after the change, so it starts at 02:00 UTC.
        Assert.Contains(prices.Slots, slot => slot.StartUtc == new DateTimeOffset(2026, 10, 25, 2, 0, 0, TimeSpan.Zero));
    }
}
