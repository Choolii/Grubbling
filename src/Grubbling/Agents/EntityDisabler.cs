using Grubbling.Disk;
using Grubbling.Executor;
using Grubbling.HomeAssistant;
using Grubbling.Settings;

namespace Grubbling.Agents;

// Runs an approved request to disable an entity. The rules are checked again first, since the agent, its scope or the
// instructions may have changed while the request waited. Dry run disables nothing, and says so. Every outcome is logged.
public sealed class EntityDisabler(
    HomeAssistantClient homeAssistant,
    HomeAssistantEvents socket,
    StorageNeeds needs,
    ActionLog log,
    GrubblingSettings settings,
    TimeProvider timeProvider)
{
    public async Task<string> RunAsync(Agent agent, AgentActionRequest request, CancellationToken ct)
    {
        var entityId = request.EntityId ?? string.Empty;

        var areas = await homeAssistant.GetEntityAreasAsync(ct);
        var problem = EntityDisableRules.Problem(agent, entityId, areas.GetValueOrDefault(entityId), await needs.LoadAsync(ct));
        if (problem is not null)
        {
            var skipped = $"Did not disable {entityId}: {problem}";
            await LogAsync(agent, entityId, LogKinds.Skipped, skipped, ct);
            return skipped;
        }

        if (settings.DryRun)
        {
            var dryRun = $"Dry run: {entityId} would have been disabled. {request.Reason}";
            await LogAsync(agent, entityId, LogKinds.DryRun, dryRun, ct);
            return dryRun;
        }

        try
        {
            await socket.DisableEntityAsync(entityId, ct);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Net.WebSockets.WebSocketException)
        {
            var failed = $"Could not disable {entityId}: {ex.Message}";
            await LogAsync(agent, entityId, LogKinds.Failed, failed, ct);
            return failed;
        }

        var done = $"Disabled {entityId}. {request.Reason} Turn it on again under Settings → Entities.";
        await LogAsync(agent, entityId, LogKinds.Ran, done, ct);
        return done;
    }

    Task LogAsync(Agent agent, string entityId, string kind, string message, CancellationToken ct)
    {
        return log.AddAsync(new LogEntry
        {
            TimeUtc = timeProvider.GetUtcNow(),
            Kind = kind,
            AgentId = agent.Id,
            AgentName = agent.Name,
            EntityId = entityId,
            Service = AgentActionServices.DisableEntity,
            Message = message
        }, ct);
    }
}
