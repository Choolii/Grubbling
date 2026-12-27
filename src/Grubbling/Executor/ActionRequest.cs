using System.Text.Json;

namespace Grubbling.Executor;

// One service call an instruction wants made. The runner checks it again before it touches Home Assistant.
public sealed record ActionRequest
{
    // The instruction that asked for the call. Empty for a call an agent asked for, which names its agent in AgentId instead.
    public required string InstructionId { get; init; }

    // The agent that asked for the call, when an agent did. Its checks replace the instruction check (see ServiceRunner).
    public string? AgentId { get; init; }

    public bool PreviewOnly { get; init; }

    // Written as domain.service, such as switch.turn_on.
    public required string Service { get; init; }

    // Null for notify actions, which go to the user's phone and name no device.
    public string? EntityId { get; init; }

    // Extra service data, such as the text of a notification.
    public Dictionary<string, JsonElement>? Data { get; init; }

    // One plain sentence, such as "Floor heat on before the morning shower". It goes into the log as the reason.
    public required string Reason { get; init; }

    // When the call was planned, if it was. A planned call that runs late is still shown with its planned time.
    public DateTimeOffset? PlannedUtc { get; init; }

    // A restore puts back a setting Grubbling changed. It may run after the instruction was paused (see ServiceRunner).
    public bool IsRestore { get; init; }

    // The second try of a call the device did not follow (see StateFollowThrough). It is checked again, but not tried a third time.
    public bool IsRetry { get; init; }

    // Sent again because the device came back from unavailable. It does not wait for the device a second time.
    public bool IsAfterReturn { get; init; }
}
