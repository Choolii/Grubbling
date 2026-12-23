using Grubbling.HomeModel;
using Grubbling.Rules;

namespace Grubbling.Agents;

// What a request is about, in words: the device and what it does, or the instruction and whether it pauses or resumes.
// The notification and the Home page both use it, so they name the same thing.
public sealed class AgentActionDescriber(DeviceLookup devices, InstructionStore instructions)
{
    public async Task<string> SubjectAsync(AgentActionRequest request, CancellationToken ct = default)
    {
        // A change from the chat has its words already, written when the card was made.
        if (request.Title is not null)
        {
            return $"{request.Title}: {request.Details}";
        }

        if (request.InstructionId is not null)
        {
            // The store answers null for a missing instruction, so a deleted one is named by its id instead of failing.
            var instruction = await instructions.GetAsync(request.InstructionId, ct);
            return AgentActionWords.InstructionSubject(instruction?.Text ?? request.InstructionId, request.Service);
        }

        var entityId = request.EntityId ?? string.Empty;
        var device = await devices.FindDeviceAsync(entityId, ct);
        var name = device?.Name ?? entityId;

        if (request.Service == AgentActionServices.PurgeHistory)
        {
            return AgentActionWords.PurgeSubject(name, request.KeepDays ?? 0);
        }

        return AgentActionWords.DeviceSubject(name, request.Service, request.Data);
    }
}
