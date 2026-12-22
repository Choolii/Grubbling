using Microsoft.Extensions.Logging;
using Grubbling.Automations;
using Grubbling.Executor;
using Grubbling.HomeModel;

namespace Grubbling.Rules;

// When the user protects a device, every active instruction that changes it is paused: a rule, a goal and an adjustment. A rule runs
// as a Home Assistant automation, so the executor cannot stop it on its own. A paused goal is not planned any more, so
// the planner stops giving it actions. ServiceRunner still refuses a protected device as the last line of defence.
// Transient: it holds the services that call Home Assistant.
public sealed class ProtectionPauses(
    InstructionStore store,
    InstructionService instructions,
    DeviceLookup devices,
    ActionLog log,
    TimeProvider timeProvider,
    ILogger<ProtectionPauses> logger)
{
    // Called right after a device profile is saved. Pauses the active instructions of the device when it is protected.
    public async Task PauseOfDeviceAsync(string entityId, CancellationToken ct = default)
    {
        var device = await devices.FindDeviceAsync(entityId, ct);
        if (device is null || !device.IsProtected)
        {
            return;
        }

        foreach (var instruction in await ActiveUsingAsync(entityId, ct))
        {
            await SafeRun.RunAsync(() => PauseOneAsync(instruction, device.Name, ct), logger, LogLevel.Error, ct,
                "Could not pause instruction {InstructionId}, which changes the protected device {EntityId}.", instruction.Id, entityId);
        }
    }

    // The safety net for the automation sync. It catches a device that became protected another way, and a pause that
    // failed earlier, such as when Home Assistant was down.
    public async Task PauseProtectedAsync(CancellationToken ct = default)
    {
        var active = (await store.ListAsync(ct)).Where(IsActive).ToList();
        var entityIds = active.SelectMany(TargetsOf).Distinct().ToList();

        foreach (var entityId in entityIds)
        {
            await SafeRun.RunAsync(() => PauseOfDeviceAsync(entityId, ct), logger, LogLevel.Error, ct,
                "Could not check the instructions of device {EntityId} for protection.", entityId);
        }
    }

    async Task<List<Instruction>> ActiveUsingAsync(string entityId, CancellationToken ct)
    {
        var all = await store.ListAsync(ct);
        return all.Where(instruction => IsActive(instruction) && TargetsOf(instruction).Contains(entityId)).ToList();
    }

    async Task PauseOneAsync(Instruction instruction, string deviceName, CancellationToken ct)
    {
        var name = string.IsNullOrWhiteSpace(instruction.Summary) ? instruction.Text : instruction.Summary;

        // A rule whose automation was changed in Home Assistant is not overwritten or paused by Grubbling. The user decides
        // first, so the log says what is left to do.
        if (instruction.AutomationFlag == AutomationFlags.Changed)
        {
            await LogAsync(instruction, LogKinds.Warning,
                $"Could not pause \"{name}\", because {deviceName} is protected. Its automation was changed in Home Assistant, so choose what to do with it first.", ct);
            return;
        }

        await instructions.PauseAsync(instruction.Id, ct);
        await LogAsync(instruction, LogKinds.Paused, $"Paused \"{name}\" because {deviceName} is now protected.", ct);
    }

    async Task LogAsync(Instruction rule, string kind, string message, CancellationToken ct)
    {
        var entry = new LogEntry
        {
            TimeUtc = timeProvider.GetUtcNow(),
            Kind = kind,
            InstructionId = rule.Id,
            Message = message
        };

        await log.AddAsync(entry, ct);
    }

    static bool IsActive(Instruction instruction)
    {
        return instruction.Status == InstructionStatus.Active;
    }

    // The devices an instruction changes or plans: a goal's device, an adjustment's device, and the device of each rule
    // action. A notify action names none, so it has no device to protect.
    static List<string> TargetsOf(Instruction instruction)
    {
        var targets = new List<string>();
        var adjustmentEntityId = instruction.Adjustment?.EntityId;
        if (!string.IsNullOrWhiteSpace(adjustmentEntityId))
        {
            targets.Add(adjustmentEntityId);
        }

        var goalEntityId = instruction.Goal?.EntityId;
        if (!string.IsNullOrWhiteSpace(goalEntityId))
        {
            targets.Add(goalEntityId);
        }

        foreach (var action in instruction.Rule?.Actions ?? [])
        {
            var entityId = action?.EntityId;
            if (!string.IsNullOrWhiteSpace(entityId))
            {
                targets.Add(entityId);
            }
        }

        return targets;
    }
}
