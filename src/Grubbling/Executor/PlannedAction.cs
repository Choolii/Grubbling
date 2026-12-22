using System.Text.Json;

namespace Grubbling.Executor;

// One timed service call. M4's planner makes these for goals, and the executor runs them at AtUtc.
public sealed record PlannedAction
{
    // Short, so it is easy to read and to name in a URL.
    public string Id { get; init; } = Guid.NewGuid().ToString("N")[..8];

    public string InstructionId { get; init; } = string.Empty;

    // A due action may already have left the queue when its instruction goes live.
    public bool PreviewOnly { get; init; }

    public DateTimeOffset AtUtc { get; init; }

    // Written as domain.service, such as switch.turn_on.
    public string Service { get; init; } = string.Empty;

    public string? EntityId { get; init; }

    public Dictionary<string, JsonElement>? Data { get; init; }

    // One plain sentence, shown in the log as the reason.
    public string Reason { get; init; } = string.Empty;
}
