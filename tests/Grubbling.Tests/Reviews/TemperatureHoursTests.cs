using System.Text.Json;
using Grubbling.HomeAssistant;
using Grubbling.Reviews;
using Xunit;

namespace Grubbling.Tests.Reviews;

// The tank's own temperature through a day, by hour. The fixture is a real-looking day: warm in the morning, a shower
// that empties the tank in the evening, and a reheat after it.
public sealed class TemperatureHoursTests
{
    static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");

    static readonly DateOnly Day = new(2026, 11, 6);

    // Local times are one hour behind UTC in November, so 06:10 local is 05:10 UTC.
    const string Fixture = """
        [
          {"entity_id":"water_heater.tank","state":"electric","attributes":{"current_temperature":46.5},"last_updated":"2026-11-05T22:50:00+00:00"},
          {"entity_id":"water_heater.tank","state":"electric","attributes":{"current_temperature":47},"last_updated":"2026-11-06T05:10:00+00:00"},
          {"entity_id":"water_heater.tank","state":"electric","attributes":{"current_temperature":46},"last_updated":"2026-11-06T05:40:00+00:00"},
          {"entity_id":"water_heater.tank","state":"electric","attributes":{"current_temperature":47},"last_updated":"2026-11-06T18:10:00+00:00"},
          {"entity_id":"water_heater.tank","state":"electric","attributes":{"current_temperature":23},"last_updated":"2026-11-06T18:20:00+00:00"},
          {"entity_id":"water_heater.tank","state":"electric","attributes":{"current_temperature":30},"last_updated":"2026-11-06T18:45:00+00:00"},
          {"entity_id":"water_heater.tank","state":"electric","attributes":{"current_temperature":40},"last_updated":"2026-11-06T19:05:00+00:00"},
          {"entity_id":"water_heater.tank","state":"electric","attributes":{"friendly_name":"Hot water"},"last_updated":"2026-11-06T20:00:00+00:00"},
          {"entity_id":"water_heater.tank","state":"electric","attributes":{"current_temperature":"unknown"},"last_updated":"2026-11-06T21:00:00+00:00"}
        ]
        """;

    [Fact]
    public void Of_GivesTheLowestAndHighestReading_OfEachHour()
    {
        var hours = TemperatureHours.Of(History(Fixture), Day, Zone);

        Assert.Equal(new HourTemperature(46m, 47m), hours["06"]);
        Assert.Equal(new HourTemperature(40m, 40m), hours["20"]);
    }

    // The shower: the tank goes from 47 to 23 within the hour, so that hour's low is 23 and its high is 47.
    [Fact]
    public void Of_ShowsASharpDrop_AsTheLowAndHighOfItsHour()
    {
        var hours = TemperatureHours.Of(History(Fixture), Day, Zone);

        Assert.Equal(new HourTemperature(23m, 47m), hours["19"]);
    }

    [Fact]
    public void Of_KeepsTheHoursInOrder_AndLeavesOutAnHourWithNoReading()
    {
        var hours = TemperatureHours.Of(History(Fixture), Day, Zone);

        Assert.Equal(["06", "19", "20"], hours.Keys);
    }

    // The state before midnight belongs to yesterday, and a state with no number has no reading.
    [Fact]
    public void Of_LeavesOutTheReadingsOfAnotherDay()
    {
        var hours = TemperatureHours.Of(History(Fixture), Day, Zone);

        Assert.DoesNotContain(hours.Keys, hour => hour == "23");
        Assert.DoesNotContain(hours.Keys, hour => hour == "21");
    }

    [Fact]
    public void Of_IsEmpty_WhenThereIsNoHistory()
    {
        Assert.Empty(TemperatureHours.Of([], Day, Zone));
    }

    static List<EntityState> History(string json)
    {
        return JsonSerializer.Deserialize<List<EntityState>>(json) ?? [];
    }
}
