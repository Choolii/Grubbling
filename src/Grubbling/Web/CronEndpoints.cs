using Grubbling.Agents;
using Grubbling.HomeModel;
using Grubbling.Llm;

namespace Grubbling.Web;

// The cron expression of an agent over HTTP: the preview the form shows under it, and the AI's help in writing it.
// Nothing here is saved, and nothing in the home changes.
public static class CronEndpoints
{
    // A sentence about when something runs is short. A long text would only cost the AI's tokens.
    const int MaxTextLength = 500;

    public static WebApplication MapCronEndpoints(this WebApplication app)
    {
        app.MapGet("/api/agents/cron/preview", PreviewAsync);
        app.MapPost("/api/agents/cron/suggest", SuggestAsync);

        return app;
    }

    static async Task<IResult> PreviewAsync(string? expression, HomeClock clock, TimeProvider time, CancellationToken ct)
    {
        var zone = await clock.TryZoneAsync(ct);
        if (zone is null)
        {
            return NoZone();
        }

        return Results.Ok(CronPreview.Of(expression, zone, time.GetUtcNow()));
    }

    // The drafting model answers, the same as the instructions do. Without one the answer is 409, with the usual message.
    static async Task<IResult> SuggestAsync(
        TextRequest request,
        ProviderStore providers,
        CronSuggester suggester,
        HomeClock clock,
        TimeProvider time,
        CancellationToken ct)
    {
        var text = request.Text?.Trim() ?? string.Empty;
        if (text.Length == 0)
        {
            return Results.BadRequest(new { error = "Write when it should run, in your own words." });
        }

        if (text.Length > MaxTextLength)
        {
            return Results.BadRequest(new { error = $"The text is at most {MaxTextLength} characters." });
        }

        var model = await providers.GetForJobAsync(AiJob.Draft, ct);
        if (model is null)
        {
            return Results.Conflict(new { error = NoAiProviderException.NotSetUpMessage });
        }

        var zone = await clock.TryZoneAsync(ct);
        if (zone is null)
        {
            return NoZone();
        }

        return await AskAsync(suggester, model, text, zone, time.GetUtcNow(), ct);
    }

    // Each failure of the AI has its own status and its reason, so the form can show it in the answer's place.
    static async Task<IResult> AskAsync(
        CronSuggester suggester,
        ResolvedModel model,
        string text,
        TimeZoneInfo zone,
        DateTimeOffset nowUtc,
        CancellationToken ct)
    {
        try
        {
            var answer = await suggester.SuggestAsync(model, text, zone, nowUtc, ct);
            var preview = answer.Cron is null ? null : CronPreview.Of(answer.Cron, zone, nowUtc);
            return Results.Ok(new CronSuggestionView(answer.Cron, answer.Explanation, answer.Problem, preview));
        }
        catch (CronAnswerException ex)
        {
            return Results.Json(new { error = ex.Message }, statusCode: StatusCodes.Status502BadGateway);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // The AI's own time limit ran out, not the caller leaving. Local models are slow, so this is a real case.
            return Results.Json(new { error = "The AI took too long to answer. Try again." }, statusCode: StatusCodes.Status504GatewayTimeout);
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException)
        {
            return Results.Json(new { error = $"The AI did not answer: {ex.Message}" }, statusCode: StatusCodes.Status502BadGateway);
        }
    }

    static IResult NoZone()
    {
        return Results.Json(
            new { error = "Grubbling has not read the home's time zone yet. Try again in a minute." },
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
}

// The AI's answer as the form reads it. Preview is null when there is no expression to preview.
public sealed record CronSuggestionView(string? Cron, string Explanation, string? Problem, CronPreviewView? Preview);
