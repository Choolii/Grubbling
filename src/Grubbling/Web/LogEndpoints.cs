using Grubbling.Executor;

namespace Grubbling.Web;

public static class LogEndpoints
{
    // The log keeps at most this many entries, so a larger limit could never return more.
    const int DefaultLimit = 100;
    const int MaxLimit = ActionLog.MaxEntries;

    public static WebApplication MapLogEndpoints(this WebApplication app)
    {
        app.MapGet("/api/log", ListLogAsync);
        app.MapGet("/api/overrides", ListOverridesAsync);
        app.MapDelete("/api/overrides/{entityId}", ClearOverrideAsync);

        return app;
    }

    static async Task<IResult> ListLogAsync(int? limit, string? instructionId, ActionLog log, CancellationToken ct)
    {
        var count = limit ?? DefaultLimit;
        if (count < 1 || count > MaxLimit)
        {
            return Results.BadRequest(new { error = $"limit must be between 1 and {MaxLimit}." });
        }

        var entries = await log.ListAsync(count, ct, instructionId);
        return Results.Ok(entries);
    }

    static async Task<IResult> ListOverridesAsync(OverrideTracker overrides, TimeProvider timeProvider, CancellationToken ct)
    {
        var active = await overrides.ActiveOverridesAsync(timeProvider.GetUtcNow(), ct);
        return Results.Ok(active);
    }

    // Clearing an override lets Grubbling act on the device again, from the next trigger on.
    static async Task<IResult> ClearOverrideAsync(string entityId, OverrideTracker overrides, CancellationToken ct)
    {
        var cleared = await overrides.ClearAsync(entityId, ct);
        if (cleared)
        {
            return Results.NoContent();
        }

        return Results.NotFound(new { error = $"No override for '{entityId}'." });
    }
}
