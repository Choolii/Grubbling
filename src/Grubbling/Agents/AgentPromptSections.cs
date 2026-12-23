namespace Grubbling.Agents;

// The parts of the system prompt about the agent's own memory and its chat with the user. Each part starts with its heading,
// so the AI can tell the parts apart. The notes are read at every run; the conversation only in a chat run.
public static class AgentPromptSections
{
    // The newest messages of the chat that a chat run is shown. Older ones are left out, to keep the prompt short.
    public const int ConversationLimit = 20;

    // A long reply is cut in the prompt, so an old answer does not crowd out the rest.
    public const int ConversationTextLimit = 4000;

    // The newest suggestions the agent is told about. The ones still waiting for the user come first, because they are never left out.
    public const int SuggestionLimit = 10;

    public static string Notes(IReadOnlyList<AgentNote> notes)
    {
        if (notes.Count == 0)
        {
            return "You have no notes yet.";
        }

        var lines = notes.Select(NoteLine);
        return "Your notes (your own memory, newest last):\n" + string.Join("\n", lines);
    }

    // A note the user wrote is marked, so the agent knows to leave it as it is when it tidies its notes.
    static string NoteLine(AgentNote note)
    {
        var line = $"- [{note.Id}] {note.Text}";
        return note.Source == AgentNoteSources.User ? line + " (written by the user)" : line;
    }

    // The suggestions the agent made and what the user did with them, so it does not suggest the same again.
    public static string Suggestions(IReadOnlyList<AgentSuggestion> suggestions)
    {
        var lines = Chosen(suggestions).Select(SuggestionLine);
        return "Your suggestions (newest last):\n" + string.Join("\n", lines);
    }

    // Every one waiting for the user, then the newest decided ones up to the limit. Oldest first, as they are listed.
    static List<AgentSuggestion> Chosen(IReadOnlyList<AgentSuggestion> suggestions)
    {
        var waiting = suggestions.Where(item => item.Status == AgentSuggestionStatus.Open).ToList();
        var decided = suggestions
            .Where(item => item.Status != AgentSuggestionStatus.Open)
            .OrderByDescending(item => item.CreatedUtc)
            .Take(Math.Max(0, SuggestionLimit - waiting.Count));

        return waiting.Concat(decided).OrderBy(item => item.CreatedUtc).ToList();
    }

    static string SuggestionLine(AgentSuggestion suggestion)
    {
        return $"- {suggestion.Kind}: {suggestion.Text} ({StatusWords(suggestion.Status)})";
    }

    static string StatusWords(string status)
    {
        return status switch
        {
            AgentSuggestionStatus.Open => "waiting for the user",
            AgentSuggestionStatus.Used => "saved by the user",
            AgentSuggestionStatus.Dismissed => "dismissed by the user",
            _ => status
        };
    }

    public static string Conversation(IReadOnlyList<AgentMessage> messages, TimeZoneInfo zone)
    {
        var lines = messages.Select(message => $"[{AgentFormat.Local(message.TimeUtc, zone)}] {message.From}: {AgentFormat.Cut(message.Text, ConversationTextLimit)}");
        return "Conversation with the user (newest last):\n" + string.Join("\n", lines);
    }
}
