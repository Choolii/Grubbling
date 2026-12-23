using Grubbling.Llm;

namespace Grubbling.Agents;

// One run of an agent: why it started, each tool call in order, and how it ended. Stored in agent-runs.json.
public sealed record AgentRun
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N")[..8];

    public string AgentId { get; init; } = string.Empty;

    // The name the agent had when it ran. The timeline keeps it, so a rename does not change what happened.
    public string AgentName { get; init; } = string.Empty;

    // "Scheduled 07:00" or "Test run".
    public string Trigger { get; init; } = string.Empty;

    public bool TestRun { get; init; }

    public DateTimeOffset StartedUtc { get; init; }

    public DateTimeOffset FinishedUtc { get; init; }

    // One of AgentRunStatus.
    public string Status { get; init; } = AgentRunStatus.Done;

    // Why the run failed. Null for a run that finished, even one that was capped.
    public string? Problem { get; init; }

    public List<AgentStep> Steps { get; init; } = [];

    // The system prompt the model was given, and what it wrote in each turn. Only the newest runs of an agent keep them,
    // since a prompt can be long. Null and empty for an older run.
    public string? Prompt { get; init; }

    public List<AgentReply> Replies { get; init; } = [];

    // The agent's last words: what it saw and did, in the language of its mission. Cut to a short length.
    public string Summary { get; init; } = string.Empty;

    // The id of the model it ran on, so its price can be found. Null for a run from before 0.40, or one that never got a model.
    public string? ModelId { get; init; }

    public string? ModelName { get; init; }

    public TokenUsage? Usage { get; init; }
}

// How a run ended. Done is the agent's own summary. Capped means it hit a limit and was asked for its summary then.
public static class AgentRunStatus
{
    public const string Done = "done";

    public const string Failed = "failed";

    public const string Capped = "capped";

    // The user pressed Stop in the chat.
    public const string Stopped = "stopped";
}
