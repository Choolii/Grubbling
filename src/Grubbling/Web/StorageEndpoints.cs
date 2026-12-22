using Grubbling.Agents;
using Grubbling.Disk;
using Grubbling.HomeAssistant;

namespace Grubbling.Web;

// The storage page: what fills the disk, one row per entity, and the requests to disable an entity or to clear its history.
// Nothing is deleted or changed here. A request only asks, and the user approves it first.
public static class StorageEndpoints
{
    public static WebApplication MapStorageEndpoints(this WebApplication app)
    {
        app.MapGet("/api/storage/summary", SummaryAsync);
        app.MapGet("/api/storage/entities", EntitiesAsync);
        app.MapPost("/api/storage/disable", AskDisableAsync);
        app.MapPost("/api/storage/purge", AskPurgeAsync);

        return app;
    }

    static async Task<IResult> SummaryAsync(StorageSummaryReader summary, CancellationToken ct)
    {
        return Results.Ok(await summary.ReadAsync(ct));
    }

    static async Task<IResult> EntitiesAsync(StorageRows rows, CancellationToken ct)
    {
        return Results.Ok(await rows.ListAsync(ct));
    }

    // A needed entity is refused here, with the reason, before the user is asked. The rules are checked again when the user
    // approves, so a change made in between is caught too.
    static async Task<IResult> AskDisableAsync(DisableEntityRequest request, HomeAssistantClient ha, StorageNeeds needs, AgentActionAsker asker, CancellationToken ct)
    {
        var entityId = request.EntityId?.Trim();
        if (string.IsNullOrWhiteSpace(entityId) || !await ha.EntityExistsAsync(entityId, ct))
        {
            return Results.BadRequest(new { error = "Entity not found." });
        }

        var reason = NeededEntities.ReasonFor(entityId, await needs.LoadAsync(ct));
        if (reason is not null)
        {
            return Results.Conflict(new { error = $"{entityId} is needed. {reason}, so it stays on.", neededBy = reason });
        }

        var agent = StoragePageAgent.For(AgentActionServices.DisableEntity);
        var action = new AgentActionRequest
        {
            EntityId = entityId,
            Service = AgentActionServices.DisableEntity,
            Reason = "Selected in the storage table."
        };

        return await AskAsync(agent, action, asker, ct);
    }

    // The same as a disable, and the days of history to keep are checked first, since a purge has no default.
    static async Task<IResult> AskPurgeAsync(PurgeHistoryRequest request, HomeAssistantClient ha, StorageNeeds needs, AgentActionAsker asker, CancellationToken ct)
    {
        var entityId = request.EntityId?.Trim();
        if (string.IsNullOrWhiteSpace(entityId) || !await ha.EntityExistsAsync(entityId, ct))
        {
            return Results.BadRequest(new { error = "Entity not found." });
        }

        var daysProblem = EntityPurgeRules.KeepDaysProblem(request.KeepDays);
        if (daysProblem is not null)
        {
            return Results.BadRequest(new { error = daysProblem });
        }

        var reason = NeededEntities.ReasonFor(entityId, await needs.LoadAsync(ct));
        if (reason is not null)
        {
            return Results.Conflict(new { error = $"{entityId} is needed. {reason}, so it stays on.", neededBy = reason });
        }

        var agent = StoragePageAgent.For(AgentActionServices.PurgeHistory);
        var action = new AgentActionRequest
        {
            EntityId = entityId,
            Service = AgentActionServices.PurgeHistory,
            KeepDays = request.KeepDays,
            Reason = "Selected in the storage table."
        };

        return await AskAsync(agent, action, asker, ct);
    }

    // The asker answers with an error object when it cannot save the request, such as when the page's agent already has too many
    // requests waiting. That answer is passed on as it is, so the page shows the reason.
    static async Task<IResult> AskAsync(Agent agent, AgentActionRequest action, AgentActionAsker asker, CancellationToken ct)
    {
        var context = new AgentToolContext(agent, TimeZoneInfo.Utc, StoragePageAgent.Id, false, new());
        var answer = await asker.AskAsync(agent, context, action, ct);

        if (answer.StartsWith("{\"error\"", StringComparison.Ordinal))
        {
            return Results.Content(answer, "application/json", statusCode: StatusCodes.Status409Conflict);
        }

        return Results.Ok(new { ok = true, entityId = action.EntityId });
    }
}

public sealed record DisableEntityRequest(string? EntityId);

public sealed record PurgeHistoryRequest(string? EntityId, int? KeepDays);
