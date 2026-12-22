using Grubbling.HomeModel;

namespace Grubbling.Web;

public static class HomeNotesEndpoints
{
    // Notes go into the AI prompt, so a long note costs tokens on every request. Keep notes short.
    const int MaxNoteLength = 500;

    public static WebApplication MapHomeNotesEndpoints(this WebApplication app)
    {
        app.MapGet("/api/home/notes", ListNotesAsync);
        app.MapPost("/api/home/notes", AddNoteAsync);
        app.MapDelete("/api/home/notes/{id}", DeleteNoteAsync);

        return app;
    }

    static async Task<IResult> ListNotesAsync(HomeStore store, CancellationToken ct)
    {
        var home = await store.LoadAsync(ct);
        return Results.Ok(home.Notes);
    }

    static async Task<IResult> AddNoteAsync(NoteRequest request, HomeStore store, CancellationToken ct)
    {
        var text = request.Text?.Trim();
        if (string.IsNullOrWhiteSpace(text))
        {
            return Results.BadRequest(new { error = "Note text is empty." });
        }

        if (text.Length > MaxNoteLength)
        {
            return Results.BadRequest(new { error = $"Note text is longer than {MaxNoteLength} characters." });
        }

        // A blank entity id means the note is about the home in general.
        var entityId = string.IsNullOrWhiteSpace(request.EntityId) ? null : request.EntityId;
        var note = await store.AddNoteAsync(text, entityId, ct);
        return Results.Ok(note);
    }

    static async Task<IResult> DeleteNoteAsync(string id, HomeStore store, CancellationToken ct)
    {
        var deleted = await store.DeleteNoteAsync(id, ct);
        if (!deleted)
        {
            return Results.NotFound(new { error = $"No note with id '{id}'." });
        }

        return Results.NoContent();
    }
}

public sealed record NoteRequest(string? Text, string? EntityId);
