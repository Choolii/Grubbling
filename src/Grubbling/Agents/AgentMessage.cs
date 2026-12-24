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

    // The answers the user can pick for a question. Empty when the user writes the answer.
    public List<string> Choices { get; init; } = [];

    // True when the user may pick more than one of the choices.
    public bool PickSeveral { get; init; }

    // The run that wrote the message. Null for a message from the user.
    public string? RunId { get; init; }

    // What the agent looked at before it answered, for the line under its reply. Empty for a message that used no tools.
    public List<AgentMessageStep> Steps { get; init; } = [];

    // How long the agent worked on its reply. Null for a question, a message from the user, and a reply from before 0.54.
    public int? WorkedSeconds { get; init; }

    // When the user has seen a message from the agent. Null while it is unread. A message from the user never has one.
    public DateTimeOffset? ReadUtc { get; init; }
}

// One tool the agent used for a reply. The arguments are cut short, and the run log has the rest, such as the tool's answer.
public sealed record AgentMessageStep(string Tool, string Arguments, bool Failed = false);

// Who wrote a chat message.
public static class AgentMessageFrom
{
    public const string User = "user";

    public const string Agent = "agent";

    // Not a message: the place where the user started a new conversation (see AgentConversation).
    public const string Mark = "mark";
}

// The limits of the chat. A message is short, and the newest ones are kept for each agent.
public static class AgentMessageRules
{
    public const int MaxLength = 2000;

    // The longest reply that is kept. An agent may need more words than the user.
    public const int MaxReplyLength = AgentRunner.ChatReplyLimit;

    // The messages kept for each agent. The oldest go when a newer one is saved.
    public const int KeptPerAgent = 200;
}
