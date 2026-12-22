namespace Grubbling.Agents;

// One message in the chat with an agent: what the user wrote, or what the agent answered or asked. Stored in agent-messages.json.
public sealed record AgentMessage
{
    // Short, like an agent's id, so it is easy to read and to name in a URL.
    public string Id { get; init; } = Guid.NewGuid().ToString("N")[..8];

    public string AgentId { get; init; } = string.Empty;

    // One of AgentMessageFrom.
    public string From { get; init; } = AgentMessageFrom.User;

    public string Text { get; init; } = string.Empty;

    public DateTimeOffset TimeUtc { get; init; }

    // True for a question the agent asked the user with ask_user. The chat shows it apart from an answer.
    public bool IsQuestion { get; init; }

    // The run that wrote the message. Null for a message from the user.
    public string? RunId { get; init; }

    // When the user has seen a message from the agent. Null while it is unread. A message from the user never has one.
    public DateTimeOffset? ReadUtc { get; init; }
}

// Who wrote a chat message.
public static class AgentMessageFrom
{
    public const string User = "user";

    public const string Agent = "agent";
}

// The limits of the chat. A message is short, and the newest ones are kept for each agent.
public static class AgentMessageRules
{
    public const int MaxLength = 2000;

    // The messages kept for each agent. The oldest go when a newer one is saved.
    public const int KeptPerAgent = 200;
}
