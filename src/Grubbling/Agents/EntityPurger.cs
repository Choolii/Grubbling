using Grubbling.Disk;
using Grubbling.Executor;
using Grubbling.HomeAssistant;
using Grubbling.Settings;

namespace Grubbling.Agents;

// Runs an approved request to clear the history of an entity. The rules are checked again first, since the agent, its scope or
// the home may have changed while the request waited. Dry run clears nothing, and says so. Every outcome is logged.
public sealed class EntityPurger(
    HomeAssistantClient homeAssistant,
    StorageNeeds needs,
    ActionLog log,
    GrubblingSettings settings,
    TimeProvider timeProvider)
{
    public async Task<string> RunAsync(Agent agent, AgentActionRequest request, CancellationToken ct)
    {
        var entityId = request.EntityId ?? string.Empty;

        var areas = await homeAssistant.GetEntityAreasAsync(ct);
        var problem = EntityPurgeRules.Problem(agent, entityId, areas.GetValueOrDefault(entityId), request.KeepDays, await needs.LoadAsync(ct));
        if (problem is not null)
        {
            var skipped = $"Did not clear the history of {entityId}: {problem}";
            await LogAsync(agent, entityId, LogKinds.Skipped, skipped, ct);
            return skipped;
        }

        var keepDays = request.KeepDays ?? 0;
        if (settings.DryRun)
        {
            var dryRun = $"Dry run: the history of {entityId} older than {keepDays} days would have been cleared.";
            await LogAsync(agent, entityId, LogKinds.DryRun, dryRun, ct);
            return dryRun;
        }

        try
        {
            // The recorder's purge is not a device service, so it is not in the list ServiceRunner allows. It is called here,
            // once, for a request the user approved.
            await homeAssistant.CallServiceAsync("recorder", "purge_entities", new { entity_id = entityId, keep_days = keepDays }, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException)
        {
            var failed = $"Could not clear the history of {entityId}: {ex.Message}";
            await LogAsync(agent, entityId, LogKinds.Failed, failed, ct);
            return failed;
        }

        var done = $"Cleared the history of {entityId} older than {keepDays} days. {request.Reason} It cannot be got back.";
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
            Service = AgentActionServices.PurgeHistory,
            Message = message
        }, ct);
    }
}
