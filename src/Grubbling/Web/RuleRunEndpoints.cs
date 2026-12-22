using Grubbling.Checks;

namespace Grubbling.Web;

public static class RuleRunEndpoints
{
    const int DefaultLimit = 30;
    const int MaxLimit = RuleRunStore.MaxPerInstruction;

    public static WebApplication MapRuleRunEndpoints(this WebApplication app)
    {
        app.MapGet("/api/rule-runs", ListRuleRunsAsync);

        return app;
    }

    // The runs of one rule, or of every rule when no id is given. Newest first.
    static async Task<IResult> ListRuleRunsAsync(string? instructionId, int? limit, RuleRunStore store, CancellationToken ct)
    {
        var count = limit ?? DefaultLimit;
        if (count < 1 || count > MaxLimit)
        {
            return Results.BadRequest(new { error = $"limit must be between 1 and {MaxLimit}." });
        }

        var runs = await store.ListAsync(string.IsNullOrWhiteSpace(instructionId) ? null : instructionId, count, ct);
        return Results.Ok(runs);
    }
}
