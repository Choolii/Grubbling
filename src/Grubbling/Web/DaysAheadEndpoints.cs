using System.Globalization;
using Grubbling.HomeModel;
using Grubbling.Outlook;

namespace Grubbling.Web;

// The AI's newest look at the coming days, for the Home tab. It changes nothing.
public static class DaysAheadEndpoints
{
    public static WebApplication MapDaysAheadEndpoints(this WebApplication app)
    {
        app.MapGet("/api/days-ahead", LatestAsync);
        return app;
    }

    // The newest look, or 204 when none has been made. Only the days from today on are shown.
    static async Task<IResult> LatestAsync(DaysAheadStore store, HomeClock clock, TimeProvider timeProvider, CancellationToken ct)
    {
        var look = await store.LoadAsync(ct);
        if (look is null)
        {
            return Results.NoContent();
        }

        var zone = clock.KnownZone() ?? await clock.TryZoneAsync(ct) ?? TimeZoneInfo.Utc;
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), zone).DateTime);
        return Results.Ok(DaysAheadView.Of(look, today));
    }
}

// The look as the page reads it. Each day has its date, "yyyy-MM-dd", and a short name such as "Sat 6 Dec".
public sealed record DaysAheadView(DateTimeOffset MadeAtUtc, string Trigger, string Summary, bool FromAi, string? ModelName, List<DayAheadView> Days)
{
    public static DaysAheadView Of(DaysAhead look, DateOnly today)
    {
        var days = look.Days
            .Where(day => day.Date >= today)
            .Select(day => new DayAheadView(
                day.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                DaysAheadText.DayName(day.Date),
                day.Kind,
                day.Note,
                day.Sure,
                day.Published))
            .ToList();

        return new DaysAheadView(look.MadeAtUtc, look.Trigger, look.Summary, look.FromAi, look.ModelName, days);
    }
}

public sealed record DayAheadView(string Date, string Name, string Kind, string Note, bool Sure, bool Published);
