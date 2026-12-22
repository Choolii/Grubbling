using System.Text.Json;
using Grubbling.HomeAssistant;
using Grubbling.Inventory;
using Xunit;

namespace Grubbling.Tests.Inventory;

// A device's week of history becomes its hours on, its usual hours and its power while on. Hours are the home's own.
public sealed class UseSummaryTests
{
    static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");

    static readonly DateTimeOffset From = new(2026, 11, 5, 0, 0, 0, TimeSpan.Zero);

    static readonly DateTimeOffset To = new(2026, 11, 12, 0, 0, 0, TimeSpan.Zero);

    // On from 01:00 to 04:00 local time, which is 00:00 to 03:00 UTC in November.
    [Fact]
    public void Summarize_GivesHoursUsualHoursAndMedianPower()
    {
        var history = new List<EntityState>
        {
            At("off", new DateTimeOffset(2026, 11, 5, 0, 0, 0, TimeSpan.Zero)),
            At("on", new DateTimeOffset(2026, 11, 10, 0, 0, 0, TimeSpan.Zero)),
            At("off", new DateTimeOffset(2026, 11, 10, 3, 0, 0, TimeSpan.Zero))
        };
        var power = new List<EntityState>
        {
            At("2100", new DateTimeOffset(2026, 11, 10, 0, 30, 0, TimeSpan.Zero)),
            At("2000", new DateTimeOffset(2026, 11, 10, 1, 30, 0, TimeSpan.Zero)),
            At("2200", new DateTimeOffset(2026, 11, 10, 2, 30, 0, TimeSpan.Zero))
        };

        var use = UseSummary.Summarize(history, power, "W", From, To, Zone);

        Assert.Equal(3m, use.Hours);
        Assert.Equal("mostly 01–03", use.UsualHours);
        Assert.Equal(2.1m, use.MedianKw);
        Assert.Equal("On 3 h this week, mostly 01–03, 2.1 kW", use.Line);
    }

    [Fact]
    public void Summarize_SaysNotOnThisWeek_WhenTheDeviceNeverRan()
    {
        var history = new List<EntityState>
        {
            At("off", From),
            At("off", new DateTimeOffset(2026, 11, 8, 0, 0, 0, TimeSpan.Zero))
        };

        var use = UseSummary.Summarize(history, [], null, From, To, Zone);

        Assert.Equal(0m, use.Hours);
        Assert.Null(use.UsualHours);
        Assert.Null(use.MedianKw);
        Assert.Equal("Not on this week", use.Line);
    }

    // One hour on, at 07:00 local, reads as one hour and a single hour of the day.
    [Fact]
    public void Summarize_NamesASingleUsualHourWithoutARange()
    {
        var history = new List<EntityState>
        {
            At("off", From),
            At("on", new DateTimeOffset(2026, 11, 9, 6, 0, 0, TimeSpan.Zero)),
            At("off", new DateTimeOffset(2026, 11, 9, 7, 0, 0, TimeSpan.Zero))
        };

        var use = UseSummary.Summarize(history, [], null, From, To, Zone);

        Assert.Equal(1m, use.Hours);
        Assert.Equal("mostly 07", use.UsualHours);
    }

    // A kilowatt sensor is read as it is. A power sensor in another unit is not read, because the draw would be a guess.
    [Fact]
    public void Summarize_ReadsKilowattsAsTheyAre_AndSkipsAnUnknownUnit()
    {
        var history = new List<EntityState>
        {
            At("off", From),
            At("on", new DateTimeOffset(2026, 11, 9, 0, 0, 0, TimeSpan.Zero)),
            At("off", new DateTimeOffset(2026, 11, 9, 1, 0, 0, TimeSpan.Zero))
        };
        var power = new List<EntityState> { At("2.5", new DateTimeOffset(2026, 11, 9, 0, 10, 0, TimeSpan.Zero)) };

        var kilowatts = UseSummary.Summarize(history, power, "kW", From, To, Zone);
        var unknown = UseSummary.Summarize(history, power, "V", From, To, Zone);

        Assert.Equal(2.5m, kilowatts.MedianKw);
        Assert.Null(unknown.MedianKw);
    }

    static EntityState At(string state, DateTimeOffset time)
    {
        return new EntityState
        {
            EntityId = "switch.heater",
            State = state,
            LastChanged = time,
            LastUpdated = time,
            Attributes = new Dictionary<string, JsonElement>()
        };
    }
}
