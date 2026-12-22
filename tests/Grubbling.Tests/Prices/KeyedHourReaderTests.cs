using System.Text.Json;
using Grubbling.HomeAssistant;
using Grubbling.Prices;
using Xunit;
using static Grubbling.Tests.Fakes.PriceFixtures;

namespace Grubbling.Tests.Prices;

// The keyed-by-hour shape, with Spain's PVPC layout: one attribute per local hour. The clock-change days are the hard part.
public sealed class KeyedHourReaderTests
{
    static readonly PriceRecipe Pvpc = new()
    {
        Shape = PriceShapes.KeyedByHour,
        Description = "Today's and tomorrow's prices, one attribute per hour.",
        Factor = 1m,
        KeyedByHour = new KeyedByHourShape { TodayPattern = "price_{HH}h", TomorrowPattern = "price_next_day_{HH}h" }
    };

    // 2026-10-25 in Stockholm: the clocks go back at 03:00, so 02:00 happens twice.
    static readonly DateOnly FallBackDay = new(2026, 10, 25);

    // 2026-03-29 in Stockholm: the clocks go forward at 02:00, so 02:00 does not exist.
    static readonly DateOnly SpringForwardDay = new(2026, 3, 29);

    [Fact]
    public void Read_GivesOneSlotPerHour_ForTodayAndTomorrow()
    {
        var sensor = PvpcSensor(today: Enumerable.Range(0, 24).Select(hour => 0.10m + hour / 100m).ToArray(), tomorrow: Enumerable.Repeat(0.30m, 24).ToArray());

        var prices = Read(Pvpc, sensor);

        Assert.Equal(48, prices.Slots.Count);
        Assert.Equal(FridayStartUtc, prices.Slots[0].StartUtc);
        Assert.Equal(FridayStartUtc.AddHours(1), prices.Slots[0].EndUtc);
        Assert.Equal(0.11m, prices.Slots[1].Price);
        Assert.Equal(FridayStartUtc.AddHours(24), prices.Slots[24].StartUtc);
    }

    [Fact]
    public void Read_SkipsAnHour_WhoseAttributeIsNotANumber()
    {
        var sensor = Sensor("""
            { "price_00h": 0.2, "price_01h": "unknown", "price_02h": null }
            """);

        var slot = Assert.Single(Read(Pvpc, sensor).Slots);

        Assert.Equal(0.2m, slot.Price);
    }

    [Fact]
    public void Read_HasNoSlotForTheHourThatDoesNotExist_OnTheDayTheClocksGoForward()
    {
        // The day has 23 hours. 02:00 is skipped, and 03:00 local is 01:00 UTC.
        var sensor = PvpcSensor(today: Enumerable.Repeat(0.2m, 24).ToArray(), tomorrow: []);

        var prices = Read(Pvpc, sensor, SpringForwardDay);

        Assert.Equal(23, prices.Slots.Count);
        var threeAm = prices.Slots.Single(slot => slot.StartUtc == new DateTimeOffset(2026, 3, 29, 1, 0, 0, TimeSpan.Zero));
        Assert.Equal(new DateTimeOffset(2026, 3, 29, 2, 0, 0, TimeSpan.Zero), threeAm.EndUtc);
    }

    [Fact]
    public void Read_ReadsTheRepeatedHourOnce_OnTheDayTheClocksGoBack()
    {
        // 02:00 happens twice. It is read at its first (summer time) occurrence, which is 00:00 UTC.
        // 03:00 local is 02:00 UTC, so the second 02:00 has no slot of its own.
        var sensor = PvpcSensor(today: Enumerable.Repeat(0.2m, 24).ToArray(), tomorrow: []);

        var prices = Read(Pvpc, sensor, FallBackDay);

        Assert.Equal(24, prices.Slots.Count);
        var twoAm = prices.Slots.Single(slot => slot.StartUtc == new DateTimeOffset(2026, 10, 25, 0, 0, 0, TimeSpan.Zero));
        Assert.Equal(new DateTimeOffset(2026, 10, 25, 1, 0, 0, TimeSpan.Zero), twoAm.EndUtc);
        Assert.Contains(prices.Slots, slot => slot.StartUtc == new DateTimeOffset(2026, 10, 25, 2, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void Read_UsesTomorrowsPattern_ForTheNextLocalDay()
    {
        var sensor = PvpcSensor(today: [], tomorrow: [0.55m]);

        var slot = Assert.Single(Read(Pvpc, sensor).Slots);

        Assert.Equal(FridayStartUtc.AddHours(24), slot.StartUtc);
        Assert.Equal(0.55m, slot.Price);
    }

    // The PVPC attributes: price_00h to price_23h for today, and price_next_day_00h to price_next_day_23h for tomorrow.
    static EntityState PvpcSensor(decimal[] today, decimal[] tomorrow)
    {
        var attributes = new Dictionary<string, JsonElement>();
        for (var hour = 0; hour < today.Length; hour++)
        {
            attributes[$"price_{hour:00}h"] = JsonSerializer.SerializeToElement(today[hour]);
        }

        for (var hour = 0; hour < tomorrow.Length; hour++)
        {
            attributes[$"price_next_day_{hour:00}h"] = JsonSerializer.SerializeToElement(tomorrow[hour]);
        }

        return new EntityState { EntityId = "sensor.pvpc", State = "0.20", Attributes = attributes };
    }
}
