using Grubbling.Agents;

namespace Grubbling.Web;

// The chat with each agent over HTTP: the list of chats, the messages of one agent, and what the user writes to it.
// A message starts a chat run, which answers in the chat. A chat run never acts on a device. Nothing here changes a device.
public static class AgentChatEndpoints
{
    public static WebApplication MapAgentChatEndpoints(this WebApplication app)
    {
        app.MapGet("/api/chats", ChatListAsync);
        app.MapGet("/api/agents/{id}/messages", MessagesAsync);
        app.MapPost("/api/agents/{id}/messages", SendAsync);
        app.MapPost("/api/agents/{id}/conversations", StartConversationAsync);

        return app;
    }

    // Grubbling itself first, always. Then one row for each agent: those with a message first, the newest message first, and
    // the others by name.
    static async Task<IResult> ChatListAsync(AgentStore agents, AgentMessageStore messages, AgentNoteStore notes, AgentQueue queue, CancellationToken ct)
    {
        var rows = new List<ChatRow>();
        foreach (var agent in await agents.ListAsync(ct))
        {
            rows.Add(await RowAsync(agent, messages, notes, queue, ct));
        }

        var main = await RowAsync(MainAgent.Build(), messages, notes, queue, ct);
        return Results.Ok(Sorted(rows).Prepend(main).ToList());
    }

    static async Task<ChatRow> RowAsync(Agent agent, AgentMessageStore messages, AgentNoteStore notes, AgentQueue queue, CancellationToken ct)
    {
        // The messages are read oldest first, so the last one is the newest.
        var all = await messages.ListAsync(agent.Id, ct);
        var newest = all.LastOrDefault();
        var unread = all.Count(message => message.From == AgentMessageFrom.Agent && message.ReadUtc is null);
        var noteCount = (await notes.ListAsync(agent.Id, ct)).Count;

        return new ChatRow(
            agent.Id,
            agent.Name,
            agent.Status,
            queue.IsBusy(agent.Id),
            unread,
            noteCount,
            MainAgent.Is(agent.Id),
            newest is null ? null : new ChatLastMessage(newest.From, newest.Text, newest.TimeUtc, newest.IsQuestion));
    }

    static List<ChatRow> Sorted(List<ChatRow> rows)
    {
        var withMessages = rows
            .Where(row => row.LastMessage is not null)
            .OrderByDescending(row => row.LastMessage!.TimeUtc);

        var withoutMessages = rows
            .Where(row => row.LastMessage is null)
            .OrderBy(row => row.Name, StringComparer.OrdinalIgnoreCase);

        return withMessages.Concat(withoutMessages).ToList();
    }

    // Reading the chat marks the agent's messages as read. The messages come oldest first, with the agent's suggestions beside them.
    static async Task<IResult> MessagesAsync(
        string id,
        AgentChatRuns chats,
        AgentMessageStore messages,
        AgentSuggestionStore suggestions,
        AgentActionStore requests,
        AgentQueue queue,
        TimeProvider time,
        CancellationToken ct)
    {
        var agent = await chats.FindAsync(id, ct);
        if (agent is null)
        {
            return NoAgent(id);
        }

        await messages.MarkReadAsync(agent.Id, time.GetUtcNow(), ct);
        var list = await messages.ListAsync(agent.Id, ct);
        var shown = await SuggestionsAsync(agent.Id, suggestions, time, ct);

        return Results.Ok(new ConversationView(
            agent.Id,
            agent.Name,
            queue.IsBusy(agent.Id),
            MainAgent.Is(agent.Id),
            list.Select(MessageView.Of).ToList(),
            shown,
            await ChangesAsync(agent.Id, requests, time, ct)));
    }

    // The suggestions the chat shows for one agent: the open ones, and the ones decided in the last 7 days.
    static async Task<List<SuggestionView>> SuggestionsAsync(string agentId, AgentSuggestionStore suggestions, TimeProvider time, CancellationToken ct)
    {
        var all = await suggestions.ListAsync(ct);
        return AgentSuggestionSelection.For(all, agentId, time.GetUtcNow()).Select(SuggestionView.Of).ToList();
    }

    // The changes asked for in this chat, answered ones too. Only the chat with Grubbling has any.
    static async Task<List<ChatChangeView>> ChangesAsync(string agentId, AgentActionStore requests, TimeProvider time, CancellationToken ct)
    {
        var all = await requests.ListAllAsync(ct);
        return all
            .Where(request => request.AgentId == agentId && request.Title is not null)
            .Select(request => ChatChangeView.Of(request, time.GetUtcNow()))
            .ToList();
    }

    // The message is saved first, so a run that is ending now sees it. A busy agent answers it when its run ends.
    static async Task<IResult> SendAsync(
        string id,
        TextRequest? body,
        AgentMessageStore messages,
        AgentChatRuns chats,
        TimeProvider time,
        CancellationToken ct)
    {
        var agent = await chats.FindAsync(id, ct);
        if (agent is null)
        {
            return NoAgent(id);
        }

        var text = body?.Text?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(text))
        {
            return Refused("text is needed: what you want to say to the agent.");
        }

        if (text.Length > AgentMessageRules.MaxLength)
        {
            return Refused($"text is at most {AgentMessageRules.MaxLength} characters.");
        }

        var message = new AgentMessage
        {
            AgentId = agent.Id,
            From = AgentMessageFrom.User,
            Text = text,
            TimeUtc = time.GetUtcNow()
        };

        await messages.AddAsync(message, ct);
        chats.TryQueue(agent.Id);

        return Results.Accepted($"/api/agents/{agent.Id}/messages", MessageView.Of(message));
    }

    // Marks where a new conversation starts. Refused while the agent works, since its reply would land in the new one.
    static async Task<IResult> StartConversationAsync(
        string id,
        AgentMessageStore messages,
        AgentChatRuns chats,
        AgentQueue queue,
        TimeProvider time,
        CancellationToken ct)
    {
        var agent = await chats.FindAsync(id, ct);
        if (agent is null)
        {
            return NoAgent(id);
        }

        if (queue.IsBusy(agent.Id))
        {
            return Results.Conflict(new { error = $"{agent.Name} is working. Wait for the answer, or press Stop first." });
        }

        // An empty conversation is new already, so a second press adds nothing.
        var current = AgentConversation.Current(await messages.ListAsync(agent.Id, ct));
        if (current.Count > 0)
        {
            await messages.AddAsync(AgentConversation.Mark(agent.Id, time.GetUtcNow()), ct);
        }

        return Results.NoContent();
    }

    static IResult NoAgent(string id)
    {
        return Results.NotFound(new { error = $"No agent with id '{id}'." });
    }

    static IResult Refused(string problem)
    {
        return Results.BadRequest(new { error = problem });
    }
}

// One agent's row in the chat list: its name and status, whether it is busy, how many messages are unread and how many notes it has.
// Main is true for Grubbling itself, which the list pins first.
public sealed record ChatRow(
    string AgentId,
    string Name,
    string Status,
    bool Busy,
    int Unread,
    int NoteCount,
    bool Main,
    ChatLastMessage? LastMessage);

// The newest message of a chat, as the list shows it.
public sealed record ChatLastMessage(string From, string Text, DateTimeOffset TimeUtc, bool IsQuestion);

// The chat of one agent, oldest message first. The suggestions are shown in the chat by their creation time.
// Main is true for Grubbling itself, which has no profile page.
public sealed record ConversationView(string AgentId, string Name, bool Busy, bool Main, List<MessageView> Messages, List<SuggestionView> Suggestions, List<ChatChangeView> Changes);

// One message as the chat shows it, or the mark where a new conversation starts.
public sealed record MessageView(string Id, string From, string Text, DateTimeOffset TimeUtc, bool IsQuestion, List<string> Choices, bool PickSeveral, string? RunId, List<AgentMessageStep> Steps, int? WorkedSeconds)
{
    public static MessageView Of(AgentMessage message)
    {
        return new MessageView(message.Id, message.From, message.Text, message.TimeUtc, message.IsQuestion, message.Choices, message.PickSeveral, message.RunId, message.Steps, message.WorkedSeconds);
    }
}

// One change as the chat shows it: a card with what will happen, and Approve and Reject while it waits. The answers go to
// api/agents/actions. An approved one has no outcome while it runs.
public sealed record ChatChangeView(string Id, string Title, string Details, string Status, string? Outcome, DateTimeOffset CreatedUtc)
{
    public static ChatChangeView Of(AgentActionRequest request, DateTimeOffset now)
    {
        return new ChatChangeView(request.Id, request.Title!, request.Details ?? string.Empty, request.StatusAt(now), request.Outcome, request.CreatedUtc);
    }
}

// One suggestion as the chat shows it: a card on the agent's side. Status is open, used or dismissed.
public sealed record SuggestionView(string Id, string Kind, string Text, string Reason, string Status, DateTimeOffset CreatedUtc)
{
    public static SuggestionView Of(AgentSuggestion suggestion)
    {
        return new SuggestionView(suggestion.Id, suggestion.Kind, suggestion.Text, suggestion.Reason, suggestion.Status, suggestion.CreatedUtc);
    }
}
