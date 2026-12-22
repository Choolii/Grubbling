namespace Grubbling.Executor;

// One line in the action log. Message is the reason, in one plain sentence, that the user reads in the UI.
public sealed record LogEntry
{
    public DateTimeOffset TimeUtc { get; init; }

    // One of the values in LogKinds.
    public string Kind { get; init; } = string.Empty;

    public string? InstructionId { get; init; }

    public string? EntityId { get; init; }

    public string? Service { get; init; }

    public string Message { get; init; } = string.Empty;

    // The facts behind the message, as label and value pairs (see LogDetail). Null for an entry that has none.
    public List<LogDetail>? Details { get; init; }

    // The running blocks a plan chose. Only plan entries have them (see LogBlock).
    public List<LogBlock>? Blocks { get; init; }

    // Only an agent's notification has it: the agent's id, which stays the same when the agent is renamed. A daily cap counts by it.
    public string? AgentId { get; init; }

    // Only an agent's note or notification has it: the name the agent had when it wrote the note. Null for every other entry.
    public string? AgentName { get; init; }

    // Only a notification an agent sent has it: its title. The message is the text of the notification.
    public string? Title { get; init; }

    // Only a notification that asks the user to approve an agent's action has it: the id of that request. The notify tool's
    // daily cap does not count these, because asking is part of acting, not a notification the agent chose to send.
    public string? RequestId { get; init; }
}
