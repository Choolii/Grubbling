using Grubbling.Executor;

namespace Grubbling.Web;

public static class PlanEndpoints
{
    public static WebApplication MapPlanEndpoints(this WebApplication app)
    {
        app.MapGet("/api/plan", ListPlanAsync);

        return app;
    }

    // Soonest first. Planned actions are removed when they run, so this is what is still waiting.
    static async Task<IResult> ListPlanAsync(PlanQueue plan, CancellationToken ct)
    {
        var items = await plan.ListAsync(ct);
        return Results.Ok(items);
    }
}
