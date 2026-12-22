using System.Globalization;
using Grubbling.HomeModel;
using Grubbling.Reviews;

namespace Grubbling.Web;

// The daily reviews. The page reads them, and "Make it now" makes one again. Nothing here changes a device.
public static class ReviewEndpoints
{
    const int MaxDays = ReviewHistoryText.WindowDays;
    const string DayFormat = "yyyy-MM-dd";

    public static WebApplication MapReviewEndpoints(this WebApplication app)
    {
        app.MapGet("/api/reviews", ListAsync);
        app.MapGet("/api/reviews/latest", LatestAsync);
        app.MapPost("/api/reviews/run", RunAsync);

        return app;
    }

    // The last days, newest first, and every week summary, newest first.
    static async Task<IResult> ListAsync(int? days, DayReviewStore store, HomeClock clock, TimeProvider time, CancellationToken ct)
    {
        var count = days ?? MaxDays;
        if (count < 1 || count > MaxDays)
        {
            return Results.BadRequest(new { error = $"days must be between 1 and {MaxDays}." });
        }

        var zone = await clock.TryZoneAsync(ct);
        if (zone is null)
        {
            return NoZoneAnswer();
        }

        var today = ReviewClock.LocalDay(time.GetUtcNow(), zone);
        var data = await store.LoadAsync(ct);
        var shown = data.Days
            .Where(day => day.Day >= today.AddDays(-count))
            .OrderByDescending(day => day.Day)
            .ToList();

        var weeks = data.Weeks.OrderByDescending(week => week.WeekStart).ToList();
        return Results.Ok(new ReviewListView(shown, weeks));
    }

    // Yesterday's review, or 404 when it is not made yet.
    static async Task<IResult> LatestAsync(DayReviewStore store, HomeClock clock, TimeProvider time, CancellationToken ct)
    {
        var zone = await clock.TryZoneAsync(ct);
        if (zone is null)
        {
            return NoZoneAnswer();
        }

        var yesterday = ReviewClock.LocalDay(time.GetUtcNow(), zone).AddDays(-1);
        var data = await store.LoadAsync(ct);
        var review = data.Days.FirstOrDefault(day => day.Day == yesterday);
        if (review is null)
        {
            return Results.NotFound(new { error = "The review of yesterday is not made yet. The first one is made after 01:00." });
        }

        return Results.Ok(review);
    }

    // Makes or remakes the review of one of the last 14 days. It replaces that day's review, and asks the AI again when a model is set up.
    static async Task<IResult> RunAsync(string? day, DayReviewRunner runner, HomeClock clock, TimeProvider time, CancellationToken ct)
    {
        if (!DateOnly.TryParseExact(day, DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var wanted))
        {
            return Results.BadRequest(new { error = "day must be a date such as 2026-11-09." });
        }

        var zone = await clock.TryZoneAsync(ct);
        if (zone is null)
        {
            return NoZoneAnswer();
        }

        var today = ReviewClock.LocalDay(time.GetUtcNow(), zone);
        var daysAgo = today.DayNumber - wanted.DayNumber;
        if (daysAgo < 1 || daysAgo > MaxDays)
        {
            return Results.BadRequest(new { error = $"A review can only be made for the {MaxDays} days before today." });
        }

        var review = await runner.RemakeAsync(wanted, zone, ct);
        return Results.Ok(review);
    }

    static IResult NoZoneAnswer()
    {
        return Results.Json(
            new { error = "Grubbling has not read the home's time zone yet. Try again in a minute." },
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
}

public sealed record ReviewListView(List<DayReview> Days, List<WeekSummary> Weeks);
