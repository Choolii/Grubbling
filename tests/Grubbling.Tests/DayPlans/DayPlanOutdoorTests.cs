using Grubbling.DayPlans;
using Grubbling.Heat;
using Grubbling.HomeModel;
using Grubbling.Weather;
using Xunit;

namespace Grubbling.Tests.DayPlans;

// The day plan reads the forecast from the hour running now up to 36 hours ahead, in local time, and the heat model as written.
public sealed class DayPlanOutdoorTests
{
    static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");

    static readonly DateTimeOffset Now = new(2026, 12, 3, 10, 20, 0, TimeSpan.Zero);

    [Fact]
    public void Forecast_KeepsTheRunningHourAndThe36HoursAhead_InLocalTime()
    {
        var forecast = new OutdoorForecast("weather.home",
        [
            Hour(Now.AddHours(-2), 1m),
            Hour(new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.Zero), -2m),
            Hour(new DateTimeOffset(2026, 12, 3, 11, 0, 0, TimeSpan.Zero), -3.5m),
            Hour(Now.AddHours(37), -8m)
        ]);

        var input = DayPlanOutdoor.ForecastOf(forecast, Now, Zone);

        Assert.NotNull(input);
        Assert.Equal("weather.home", input.EntityId);
        Assert.Equal(["2026-12-03 11:00", "2026-12-03 12:00"], input.Hours.Select(hour => hour.Time));
        Assert.Equal([-2m, -3.5m], input.Hours.Select(hour => hour.Temperature));
    }

    [Fact]
    public void Forecast_IsNull_WithoutAForecastOrHoursAhead()
    {
        Assert.Null(DayPlanOutdoor.ForecastOf(null, Now, Zone));
        Assert.Null(DayPlanOutdoor.ForecastOf(new OutdoorForecast("weather.home", [Hour(Now.AddHours(-3), 0m)]), Now, Zone));
    }

    [Fact]
    public void Buildings_ShowEachModel_WithWhoWroteItAndTheLocalDay()
    {
        var models = new List<HeatModel>
        {
            new() { Building = "House", Text = "Loses 0.3 °C an hour.", AgentName = "Heat model", WrittenUtc = new DateTimeOffset(2026, 12, 2, 23, 30, 0, TimeSpan.Zero) },
            new() { Building = "Cabin", Text = "Cools in 4 hours.", AgentName = "Heat model", WrittenUtc = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero) }
        };

        var buildings = DayPlanOutdoor.BuildingsOf(models, Zone);

        Assert.Equal(
            [new BuildingInput("House", "Loses 0.3 °C an hour.", "Heat model", "2026-12-03"), new BuildingInput("Cabin", "Cools in 4 hours.", "Heat model", "2026-12-01")],
            buildings);
        Assert.Null(DayPlanOutdoor.BuildingsOf([], Zone));
    }

    [Fact]
    public void Notes_KeepTheNewest_InTheOrderTheyWereWritten()
    {
        var start = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var notes = Enumerable.Range(1, DayPlanOutdoor.MaxNotes + 2)
            .Select(index => new MemoryNote { Id = $"n{index}", Text = $"Note {index}", CreatedUtc = start.AddDays(index) })
            .ToList();
        notes[^1].EntityId = "sensor.cabin_temperature";

        var kept = DayPlanOutdoor.NotesOf(notes);

        Assert.NotNull(kept);
        Assert.Equal(DayPlanOutdoor.MaxNotes, kept.Count);
        Assert.Equal("Note 3", kept[0].Text);
        Assert.Equal(new HomeNoteInput($"Note {DayPlanOutdoor.MaxNotes + 2}", "sensor.cabin_temperature"), kept[^1]);
        Assert.Null(DayPlanOutdoor.NotesOf([]));
    }

    static ForecastHour Hour(DateTimeOffset timeUtc, decimal temperature)
    {
        return new ForecastHour(timeUtc, temperature);
    }
}
