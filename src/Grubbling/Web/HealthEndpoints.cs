using Grubbling.HomeAssistant;

namespace Grubbling.Web;

public static class HealthEndpoints
{
    public static WebApplication MapHealthEndpoints(this WebApplication app)
    {
        app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
        app.MapGet("/health/ready", ReadyAsync);

        return app;
    }

    // Ready means Home Assistant answers. The error goes back in the response, so nothing is hidden.
    static async Task<IResult> ReadyAsync(
        HomeAssistantClient homeAssistant,
        ILogger<HomeAssistantClient> logger,
        CancellationToken ct)
    {
        try
        {
            var states = await homeAssistant.GetStatesAsync(ct);
            return Results.Ok(new { status = "ok", entities = states.Count });
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // The caller went away. That is not a Home Assistant failure, so do not report it as one.
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Home Assistant is not reachable");
            return Results.Json(new { status = "error", error = ex.Message }, statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }
}
