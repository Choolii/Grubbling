using Grubbling.Checks;

namespace Grubbling.Web;

public static class CheckEndpoints
{
    const int DefaultLimit = 30;
    const int MaxLimit = GoalCheckStore.MaxEntries;

    public static WebApplication MapCheckEndpoints(this WebApplication app)
    {
        app.MapGet("/api/checks", ListChecksAsync);

        return app;
    }

    // The checks of one goal, newest first. The goal's id is needed, because each goal is read on its own.
    static async Task<IResult> ListChecksAsync(string? instructionId, int? limit, GoalCheckStore store, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(instructionId))
        {
            return Results.BadRequest(new { error = "instructionId is required." });
        }

        var count = limit ?? DefaultLimit;
        if (count < 1 || count > MaxLimit)
        {
            return Results.BadRequest(new { error = $"limit must be between 1 and {MaxLimit}." });
        }

        var checks = await store.ListAsync(instructionId, count, ct);
        return Results.Ok(checks);
    }
}
