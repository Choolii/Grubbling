namespace Grubbling.Agents;

// One line of an agent's own memory, read at the start of each of its runs. Stored in agent-notes.json.
// The agent writes it with the remember tool, and the user writes or changes it on the Agents page.
public sealed record AgentNote
{
    // Short, like an agent's id, so it is easy to read and to name in a URL.
    public string Id { get; init; } = Guid.NewGuid().ToString("N")[..8];

    public string AgentId { get; init; } = string.Empty;

    public string Text { get; init; } = string.Empty;

    // One of AgentNoteSources.
    public string Source { get; init; } = AgentNoteSources.Agent;

    public DateTimeOffset CreatedUtc { get; init; }

    public DateTimeOffset UpdatedUtc { get; init; }
}

// Who wrote a note.
public static class AgentNoteSources
{
    public const string Agent = "agent";

    public const string User = "user";
}

// The limits of an agent's notes. They keep the memory short, so every run can read all of it.
public static class AgentNoteRules
{
    public const int MaxNotes = 20;

    public const int MaxLength = 1000;

    public const string FullMessage = "The agent already has 20 notes. Forget one before adding another.";

    // The sentence that says why the text is refused, or null when it is fine. The text is trimmed before it is saved.
    public static string? TextProblem(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return "text is needed: the note to keep.";
        }

        if (text.Trim().Length > MaxLength)
        {
            return $"text is at most {MaxLength} characters.";
        }

        return null;
    }
}
