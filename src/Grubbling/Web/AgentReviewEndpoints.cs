using Grubbling.Agents;

namespace Grubbling.Web;

// The weekly look back, started now from the agent's profile. It is a real run, not a test, since it writes the agent's
// notes. It waits for its answer, as Run now does, so the page can open the review when it is done.
public static class AgentReviewEndpoints
{
    public static WebApplication MapAgentReviewEndpoints(this WebApplication app)
    {
        app.MapPost("/api/agents/{id}/review", ReviewAsync);

        return app;
    }

    static async Task<IResult> ReviewAsync(string id, AgentStore agents, AgentQueue queue, AgentRunner runner, CancellationToken ct)
    {
        var agent = await agents.GetAsync(id, ct);
        if (agent is null)
        {
            return Results.NotFound(new { error = $"No agent with id '{id}'." });
        }

        if (!queue.TryReserve(agent.Id))
        {
            return Results.Conflict(new { error = "This agent is already running or waiting to run." });
        }

        try
        {
            var run = await runner.RunAsync(agent, SelfReview.Trigger, testRun: false, ct);
            return Results.Ok(run);
        }
        finally
        {
            queue.Release(agent.Id);
        }
    }
}
