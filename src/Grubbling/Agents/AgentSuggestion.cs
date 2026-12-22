namespace Grubbling.Agents;

// Something an agent proposes to the user: a new or changed instruction, or a note for the home's memory. The user answers it
// with one click on the Home page, so nothing changes in the home without the user. Stored in agent-suggestions.json.
public sealed class AgentSuggestion
{
    // Short, like an agent's id, so it is easy to read and to name in a URL.
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];

    public string AgentId { get; set; } = string.Empty;

    // The name the agent had when it suggested. The Home page shows it next to the suggestion.
    public string AgentName { get; set; } = string.Empty;

    public string RunId { get; set; } = string.Empty;

    // One of AgentSuggestionKinds.
    public string Kind { get; set; } = string.Empty;

    // The instruction as the user would write it, or the note as it would be saved.
    public string Text { get; set; } = string.Empty;

    // The instruction this changes, for an instruction suggestion. Null for a new one.
    public string? InstructionId { get; set; }

    // The device a memory note is about. Null for a note about the home as a whole.
    public string? EntityId { get; set; }

    // The handbook a handbook line is for, and its name when the agent suggested it, which the Home page shows.
    public string? HandbookId { get; set; }

    public string? HandbookName { get; set; }

    // Why the agent suggests it, in one sentence.
    public string Reason { get; set; } = string.Empty;

    // One of AgentSuggestionStatus.
    public string Status { get; set; } = AgentSuggestionStatus.Open;

    // A suggestion from a test run is kept as well, because it needs the user's answer. The page says so.
    public bool TestRun { get; set; }

    public DateTimeOffset CreatedUtc { get; set; }

    // When the user used or dismissed it. Null while it is open, and for a suggestion answered before this time was kept.
    public DateTimeOffset? DecidedUtc { get; set; }
}

public static class AgentSuggestionKinds
{
    public const string Instruction = "instruction";

    public const string Memory = "memory";

    public const string Handbook = "handbook";
}

public static class AgentSuggestionStatus
{
    public const string Open = "open";

    public const string Used = "used";

    public const string Dismissed = "dismissed";
}
