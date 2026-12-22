using Grubbling.Agents;

namespace Grubbling.Web;

// The agent's own memory over HTTP: the notes of one agent, and the user's edits to them. The agent writes its notes through
// the remember tool. The user adds, changes and forgets them here, the same as the Agents page does.
public static class AgentNoteEndpoints
{
    public static WebApplication MapAgentNoteEndpoints(this WebApplication app)
    {
        app.MapGet("/api/agents/{id}/notes", ListAsync);
        app.MapPost("/api/agents/{id}/notes", AddAsync);
        app.MapPut("/api/agents/{id}/notes/{noteId}", ChangeAsync);
        app.MapDelete("/api/agents/{id}/notes/{noteId}", ForgetAsync);

        return app;
    }

    // The notes oldest first, with the limits, so the page can show how full the memory is.
    static async Task<IResult> ListAsync(string id, AgentStore agents, AgentNoteStore notes, CancellationToken ct)
    {
        var agent = await agents.GetAsync(id, ct);
        if (agent is null)
        {
            return NoAgent(id);
        }

        var list = await notes.ListAsync(agent.Id, ct);
        return Results.Ok(new NotesView(
            agent.Id,
            agent.Name,
            AgentNoteRules.MaxNotes,
            AgentNoteRules.MaxLength,
            list.Select(NoteView.Of).ToList()));
    }

    // A note the user writes is marked as the user's, so the agent can tell it from its own.
    static async Task<IResult> AddAsync(string id, TextRequest? body, AgentStore agents, AgentNoteStore notes, TimeProvider time, CancellationToken ct)
    {
        var agent = await agents.GetAsync(id, ct);
        if (agent is null)
        {
            return NoAgent(id);
        }

        var text = body?.Text?.Trim() ?? string.Empty;
        var problem = AgentNoteRules.TextProblem(text);
        if (problem is not null)
        {
            return Refused(problem);
        }

        var now = time.GetUtcNow();
        var note = new AgentNote
        {
            AgentId = agent.Id,
            Text = text,
            Source = AgentNoteSources.User,
            CreatedUtc = now,
            UpdatedUtc = now
        };

        if (!await notes.TryAddAsync(note, ct))
        {
            return Refused(AgentNoteRules.FullMessage);
        }

        return Results.Created($"/api/agents/{agent.Id}/notes/{note.Id}", NoteView.Of(note));
    }

    // The note keeps its place and its source. Only its text and its update time change.
    static async Task<IResult> ChangeAsync(
        string id,
        string noteId,
        TextRequest? body,
        AgentStore agents,
        AgentNoteStore notes,
        TimeProvider time,
        CancellationToken ct)
    {
        var agent = await agents.GetAsync(id, ct);
        if (agent is null)
        {
            return NoAgent(id);
        }

        var text = body?.Text?.Trim() ?? string.Empty;
        var problem = AgentNoteRules.TextProblem(text);
        if (problem is not null)
        {
            return Refused(problem);
        }

        var changed = await notes.TryChangeAsync(agent.Id, noteId, text, time.GetUtcNow(), ct);
        if (changed is null)
        {
            return NoNote(noteId);
        }

        return Results.Ok(NoteView.Of(changed));
    }

    static async Task<IResult> ForgetAsync(string id, string noteId, AgentStore agents, AgentNoteStore notes, CancellationToken ct)
    {
        var agent = await agents.GetAsync(id, ct);
        if (agent is null)
        {
            return NoAgent(id);
        }

        if (!await notes.DeleteAsync(agent.Id, noteId, ct))
        {
            return NoNote(noteId);
        }

        return Results.NoContent();
    }

    static IResult NoAgent(string id)
    {
        return Results.NotFound(new { error = $"No agent with id '{id}'." });
    }

    static IResult NoNote(string noteId)
    {
        return Results.NotFound(new { error = $"No note '{noteId}' for this agent." });
    }

    static IResult Refused(string problem)
    {
        return Results.BadRequest(new { error = problem });
    }
}

// The notes of one agent, as the page reads them, with the limits.
public sealed record NotesView(string AgentId, string Name, int MaxNotes, int MaxLength, List<NoteView> Notes);

// One note as the page shows it.
public sealed record NoteView(string Id, string Text, string Source, DateTimeOffset CreatedUtc, DateTimeOffset UpdatedUtc)
{
    public static NoteView Of(AgentNote note)
    {
        return new NoteView(note.Id, note.Text, note.Source, note.CreatedUtc, note.UpdatedUtc);
    }
}
