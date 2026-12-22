using System.Globalization;
using Grubbling.HomeModel;
using Grubbling.Reviews;
using Grubbling.Timeline;

namespace Grubbling.Web;

// The Timeline tab reads one day at a time, and "Copy as text" reads the same day as plain text. Nothing here changes a device.
public static class TimelineEndpoints
{
    // Today and the days before it, as far back as the reviews are kept.
    const int MaxDaysBack = ReviewHistoryText.WindowDays;
    const string DayFormat = "yyyy-MM-dd";

    public static WebApplication MapTimelineEndpoints(this WebApplication app)
    {
        app.MapGet("/api/timeline", ReadAsync);
        app.MapGet("/api/timeline/text", ReadTextAsync);

        return app;
    }

    static async Task<IResult> ReadAsync(string? day, TimelineReader reader, HomeClock clock, TimeProvider time, CancellationToken ct)
    {
        var zone = await clock.TryZoneAsync(ct);
        if (zone is null)
        {
            return NoZoneAnswer();
        }

        if (!TryDay(day, zone, time, out var wanted, out var problem))
        {
            return Results.BadRequest(new { error = problem });
        }

        var timelineDay = await reader.ReadAsync(wanted, zone, ct);
        return Results.Ok(timelineDay);
    }

    static async Task<IResult> ReadTextAsync(string? day, TimelineReader reader, HomeClock clock, TimeProvider time, CancellationToken ct)
    {
        var zone = await clock.TryZoneAsync(ct);
        if (zone is null)
        {
            return NoZoneAnswer();
        }

        if (!TryDay(day, zone, time, out var wanted, out var problem))
        {
            return Results.BadRequest(new { error = problem });
        }

        var timelineDay = await reader.ReadAsync(wanted, zone, ct);
        var text = TimelineText.Build(timelineDay.Score, timelineDay.Events, zone, TimelineText.CopyLimit);
        return Results.Text(text, "text/plain");
    }

    // Today when no day is given. Otherwise a date from today back to MaxDaysBack days before it. Anything else is refused.
    static bool TryDay(string? text, TimeZoneInfo zone, TimeProvider time, out DateOnly day, out string problem)
    {
        var today = ReviewClock.LocalDay(time.GetUtcNow(), zone);
        if (text is null)
        {
            day = today;
            problem = string.Empty;
            return true;
        }

        if (!DateOnly.TryParseExact(text, DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out day))
        {
            problem = "day must be a date such as 2026-11-09.";
            return false;
        }

        var daysBack = today.DayNumber - day.DayNumber;
        if (daysBack < 0 || daysBack > MaxDaysBack)
        {
            problem = $"day must be today or one of the {MaxDaysBack} days before it.";
            return false;
        }

        problem = string.Empty;
        return true;
    }

    static IResult NoZoneAnswer()
    {
        return Results.Json(
            new { error = "Grubbling has not read the home's time zone yet. Try again in a minute." },
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
}
