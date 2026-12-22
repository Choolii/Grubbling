using Grubbling.Planner;

namespace Grubbling.Web;

public static class GoalPlanEndpoints
{
    public static WebApplication MapGoalPlanEndpoints(this WebApplication app)
    {
        app.MapGet("/api/goals/plans", ListPlans);

        return app;
    }

    // The latest plan of each goal. The actions are included, so the same plan can be read here or in /api/plan.
    static IResult ListPlans(PlannerStatus status)
    {
        return Results.Ok(status.List());
    }
}
