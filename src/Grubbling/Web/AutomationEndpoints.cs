using Grubbling.HomeAssistant;

namespace Grubbling.Web;

public static class AutomationEndpoints
{
    public static WebApplication MapAutomationEndpoints(this WebApplication app)
    {
        app.MapPost("/api/automations/access-check", CheckAccessAsync);

        return app;
    }

    // A failed check is still an answer, so it comes back with status 200 and the failed step in it.
    static async Task<IResult> CheckAccessAsync(AutomationAccessCheck check, CancellationToken ct)
    {
        var result = await check.RunAsync(ct);
        return Results.Ok(result);
    }
}
