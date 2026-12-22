using Grubbling.Executor;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;
using Grubbling.Rules;

namespace Grubbling.Planner;

// Warns in the action log when a goal stops while its device is still running. Grubbling stops planning the device but
// does not call it: the user decides whether it goes off, so the log says so.
// Transient: it reads the device through DeviceLookup.
public sealed class StoppedGoals(DeviceLookup devices, ActionLog log, TimeProvider timeProvider, ILogger<StoppedGoals> logger)
{
    public async Task WarnIfStillOnAsync(Instruction instruction, CancellationToken ct = default)
    {
        var entityId = instruction.Goal?.EntityId;
        if (entityId is null)
        {
            return;
        }

        var state = await TryFindStateAsync(entityId, ct);
        if (state is null || !OnTime.IsOn(state))
        {
            return;
        }

        var name = HomeOverview.ResolveName(state);
        var entry = new LogEntry
        {
            TimeUtc = timeProvider.GetUtcNow(),
            Kind = LogKinds.Warning,
            InstructionId = instruction.Id,
            EntityId = entityId,
            Message = $"{name} is still on. Grubbling has stopped planning it, so turn it off yourself if you want it off."
        };

        await log.AddAsync(entry, ct);
    }

    // Pausing must not fail because the device could not be read. The warning is then missing, and the log file says why.
    async Task<EntityState?> TryFindStateAsync(string entityId, CancellationToken ct)
    {
        try
        {
            return await devices.FindStateAsync(entityId, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not read {EntityId}, so it is not known whether it is still on.", entityId);
            return null;
        }
    }
}
