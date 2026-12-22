using Grubbling.Agents;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;
using Grubbling.Rules;

namespace Grubbling.Switches;

// Writes down each on and off of the devices Grubbling watches, with what caused it. It runs for every state change, so the
// cheap checks come first: a change that is not a switch of a watched device is dropped before anything else is read.
// Transient: the executor's scope creates it.
public sealed class DeviceSwitchRecorder(
    WatchedDevices watched,
    DeviceSwitchStore switches,
    SwitchCauses causes,
    InstructionStore instructions,
    AgentEvents events)
{
    public async Task HandleAsync(StateChange change, CancellationToken ct)
    {
        if (change.NewState is not { } newState)
        {
            return;
        }

        // A change from unavailable or unknown is not a switch, and neither is a change between two on states, such as heat to eco.
        var from = SwitchReading.Of(change.OldState);
        var to = SwitchReading.Of(newState);
        if (from is null || to is null || from == to)
        {
            return;
        }

        if (!await watched.ContainsAsync(change.EntityId, ct))
        {
            return;
        }

        var item = new DeviceSwitch
        {
            TimeUtc = newState.LastChanged,
            EntityId = change.EntityId,
            State = to,
            Cause = await causes.CauseOfAsync(change, ct),
            MinutesOn = to == SwitchReading.Off ? await MinutesOnAsync(change.EntityId, newState.LastChanged, ct) : null
        };

        await switches.AddAsync(item, ct);
        await PublishLimitHitAsync(item, newState, ct);
    }

    // A limit that turned a device off is the same thing the day review counts as a limit hit (see DayReviewMaker).
    async Task PublishLimitHitAsync(DeviceSwitch item, EntityState newState, CancellationToken ct)
    {
        if (item.State != SwitchReading.Off || item.Cause.InstructionId is not { } instructionId)
        {
            return;
        }

        var instruction = await instructions.GetAsync(instructionId, ct);
        if (instruction is null || RuleLimit.Of(instruction.Rule) is null)
        {
            return;
        }

        var name = HomeOverview.ResolveName(newState);
        events.Publish(GrubblingEventKinds.LimitHit, $"{name} was turned off by {instruction.Summary ?? instruction.Text}");
    }

    async Task<int?> MinutesOnAsync(string entityId, DateTimeOffset offUtc, CancellationToken ct)
    {
        var history = await switches.AllAsync(ct);
        return SwitchRuns.MinutesOn(history, entityId, offUtc);
    }
}
