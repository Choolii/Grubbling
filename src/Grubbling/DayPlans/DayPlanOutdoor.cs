using System.Globalization;
using System.Text.Json.Serialization;
using Grubbling.Heat;
using Grubbling.HomeModel;
using Grubbling.Weather;

namespace Grubbling.DayPlans;

// Turns the outdoor forecast, the heat models and the home's memory into what the day plan reads. Kept apart from DayPlanInputBuilder, so
// that file stays about prices and adjustments. Pure.
public static class DayPlanOutdoor
{
    // Long enough to see the coming night and the next day, short enough to keep the input small for a cheap model.
    public static readonly TimeSpan ForecastAhead = TimeSpan.FromHours(36);

    const string TimeFormat = "yyyy-MM-dd HH:mm";

    const string DayFormat = "yyyy-MM-dd";

    // Enough for a home described well, few enough to keep the input small. The newest notes are kept.
    public const int MaxNotes = 40;

    // The hours from the one that is running now, up to ForecastAhead. Null when there is no forecast, or nothing ahead.
    public static OutdoorForecastInput? ForecastOf(OutdoorForecast? forecast, DateTimeOffset nowUtc, TimeZoneInfo zone)
    {
        if (forecast is null)
        {
            return null;
        }

        var from = nowUtc.AddHours(-1);
        var until = nowUtc + ForecastAhead;
        var hours = new List<OutdoorHour>();
        foreach (var hour in forecast.Hours)
        {
            if (hour.TimeUtc <= from || hour.TimeUtc > until)
            {
                continue;
            }

            hours.Add(new OutdoorHour(LocalText(hour.TimeUtc, zone, TimeFormat), hour.Temperature));
        }

        return hours.Count == 0 ? null : new OutdoorForecastInput(forecast.EntityId, hours);
    }

    // One row per building. Null when no agent has written a model yet.
    public static List<BuildingInput>? BuildingsOf(List<HeatModel> models, TimeZoneInfo zone)
    {
        var buildings = models
            .Where(model => !string.IsNullOrWhiteSpace(model.Text))
            .Select(model => new BuildingInput(model.Building, model.Text, model.AgentName, LocalText(model.WrittenUtc, zone, DayFormat)))
            .ToList();

        return buildings.Count == 0 ? null : buildings;
    }

    // The newest notes of the home's memory, such as which building a sensor is in. Null when there are none.
    public static List<HomeNoteInput>? NotesOf(List<MemoryNote> notes)
    {
        var newest = notes
            .OrderByDescending(note => note.CreatedUtc)
            .Take(MaxNotes)
            .OrderBy(note => note.CreatedUtc)
            .Select(note => new HomeNoteInput(note.Text, note.EntityId))
            .ToList();

        return newest.Count == 0 ? null : newest;
    }

    static string LocalText(DateTimeOffset utc, TimeZoneInfo zone, string format)
    {
        return TimeZoneInfo.ConvertTime(utc, zone).ToString(format, CultureInfo.InvariantCulture);
    }
}

// The outdoor temperature forecast, one row per hour. Time is local "yyyy-MM-dd HH:mm".
public sealed record OutdoorForecastInput(string EntityId, List<OutdoorHour> Hours);

public sealed record OutdoorHour(string Time, decimal Temperature);

// What an agent learned about how one building holds its heat (see HeatModel). Written is the local day it was written.
public sealed record BuildingInput(string Building, string HeatModel, string WrittenBy, string Written);

// One note of the home's memory. EntityId is set when the note is about one device.
public sealed record HomeNoteInput(
    string Text,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? EntityId);
