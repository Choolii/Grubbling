using Grubbling.Agents;

namespace Grubbling.Web;

// The actions agents asked the user to approve, over HTTP: the ones waiting, and the answer to each. Approving runs the action at
// that moment, through the same checks as any call. Rejecting only marks it. Nothing else in the home changes here.
public static class AgentActionEndpoints
{
    public static WebApplication MapAgentActionEndpoints(this WebApplication app)
    {
        app.MapGet("/api/agents/actions", ListWaitingAsync);
        app.MapPost("/api/agents/actions/{id}/approve", ApproveAsync);
        app.MapPost("/api/agents/actions/{id}/reject", RejectAsync);

        return app;
    }

    // The requests that wait for the user, the one that expires soonest first. Each names the agent and says what it wants to do.
    static async Task<IResult> ListWaitingAsync(
        AgentActionStore requests,
        AgentStore agents,
        AgentActionDescriber describer,
        CancellationToken ct)
    {
        var allAgents = await agents.ListAsync(ct);
        var views = new List<AgentActionView>();

        foreach (var request in await requests.ListPendingAsync(ct))
        {
            var agent = allAgents.FirstOrDefault(item => item.Id == request.AgentId);
            var what = await describer.SubjectAsync(request, ct);
            var agentName = AgentNameOf(request, agent);
            views.Add(new AgentActionView(request.Id, agentName, what, request.Reason, request.ExpiresUtc, request.Service, request.EntityId, request.KeepDays));
        }

        return Results.Ok(views);
    }

    // The Storage tab's requests have no saved agent, so they are named for the page. A request whose agent was deleted says so.
    static string AgentNameOf(AgentActionRequest request, Agent? agent)
    {
        if (request.AgentId == StoragePageAgent.Id)
        {
            return StoragePageAgent.Name;
        }

        if (MainAgent.Is(request.AgentId))
        {
            return MainAgent.Name;
        }

        return agent?.Name ?? "An agent";
    }

    static async Task<IResult> ApproveAsync(string id, AgentActionApprover approver, CancellationToken ct)
    {
        return ReplyResult(await approver.ApproveAsync(id, ct));
    }

    static async Task<IResult> RejectAsync(string id, AgentActionApprover approver, CancellationToken ct)
    {
        return ReplyResult(await approver.RejectAsync(id, ct));
    }

    // A request is answered once. A second answer, or one after the time is up, is a conflict that says why.
    static IResult ReplyResult(AgentActionReply reply)
    {
        return reply.Answer switch
        {
            AgentActionAnswer.Answered => Results.Ok(new { ok = true, outcome = reply.Text }),
            AgentActionAnswer.NotFound => Results.NotFound(new { error = "No action with that id." }),
            AgentActionAnswer.Expired => Results.Conflict(new { error = "This action has expired, so nothing was done." }),
            _ => Results.Conflict(new { error = "This action has already been answered." })
        };
    }
}

// One waiting request as the Home page and the Storage tab show it. What is the device or instruction and what it does, such as
// "Pixel: turn on". EntityId and KeepDays are set for a device request, so the Storage tab can answer it with its details.
public sealed record AgentActionView(
    string Id,
    string AgentName,
    string What,
    string Reason,
    DateTimeOffset ExpiresUtc,
    string Service,
    string? EntityId,
    int? KeepDays);
