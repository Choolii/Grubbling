using Grubbling.Agents;
using Grubbling.HomeModel;

namespace Grubbling.Web;

// The agents' suggestions over HTTP, and the user's answer to each: use it, or dismiss it. Nothing in the home changes here.
// A note that is used is saved into the home's memory, the same as a note typed on the Settings page. An instruction is only
// marked used, because the Home page hands its text to the Instructions tab, where the user saves it.
public static class AgentSuggestionEndpoints
{
    public static WebApplication MapAgentSuggestionEndpoints(this WebApplication app)
    {
        app.MapGet("/api/agents/suggestions", ListOpenAsync);
        app.MapPost("/api/agents/suggestions/{id}/use", UseAsync);
        app.MapPost("/api/agents/suggestions/{id}/dismiss", DismissAsync);

        return app;
    }

    // The open suggestions, newest first. Each one carries the name of the agent that made it.
    static async Task<IResult> ListOpenAsync(AgentSuggestionStore suggestions, CancellationToken ct)
    {
        var open = (await suggestions.ListAsync(ct))
            .Where(item => item.Status == AgentSuggestionStatus.Open)
            .OrderByDescending(item => item.CreatedUtc)
            .ToList();

        return Results.Ok(open);
    }

    static async Task<IResult> UseAsync(string id, AgentSuggestionStore suggestions, HomeStore home, HandbookStore handbooks, CancellationToken ct)
    {
        var suggestion = await suggestions.GetAsync(id, ct);
        if (suggestion is null)
        {
            return NoSuggestion(id);
        }

        // Taken first, so a second click is refused and the note is saved once.
        if (!await suggestions.TryAnswerAsync(id, AgentSuggestionStatus.Used, ct))
        {
            return AlreadyAnswered();
        }

        if (suggestion.Kind == AgentSuggestionKinds.Memory)
        {
            await SaveNoteOrReopenAsync(suggestion, suggestions, home, ct);
        }

        if (suggestion.Kind == AgentSuggestionKinds.Handbook)
        {
            return await AddHandbookLineAsync(suggestion, suggestions, handbooks, ct);
        }

        return Results.Ok(new { ok = true });
    }

    // A note that could not be saved is opened again, so the user can try again.
    static async Task SaveNoteOrReopenAsync(AgentSuggestion suggestion, AgentSuggestionStore suggestions, HomeStore home, CancellationToken ct)
    {
        try
        {
            await home.AddNoteAsync(suggestion.Text, suggestion.EntityId, ct);
        }
        catch
        {
            await suggestions.SetStatusAsync(suggestion.Id, AgentSuggestionStatus.Open, CancellationToken.None);
            throw;
        }
    }

    // A handbook that is gone or full cannot take the line, so the suggestion is opened again and the user is told why.
    static async Task<IResult> AddHandbookLineAsync(AgentSuggestion suggestion, AgentSuggestionStore suggestions, HandbookStore handbooks, CancellationToken ct)
    {
        var added = await handbooks.AddNoteAsync(suggestion.HandbookId ?? string.Empty, suggestion.Text, suggestion.AgentName, ct);
        if (added is not null)
        {
            return Results.Ok(new { ok = true });
        }

        await suggestions.SetStatusAsync(suggestion.Id, AgentSuggestionStatus.Open, CancellationToken.None);
        return Results.Conflict(new { error = $"The handbook is gone or already has {Handbook.MaxNotes} lines. Remove a line first." });
    }

    static async Task<IResult> DismissAsync(string id, AgentSuggestionStore suggestions, CancellationToken ct)
    {
        if (await suggestions.GetAsync(id, ct) is null)
        {
            return NoSuggestion(id);
        }

        if (!await suggestions.TryAnswerAsync(id, AgentSuggestionStatus.Dismissed, ct))
        {
            return AlreadyAnswered();
        }

        return Results.Ok(new { ok = true });
    }

    static IResult NoSuggestion(string id)
    {
        return Results.NotFound(new { error = $"No suggestion with id '{id}'." });
    }

    // A suggestion is answered once. Saving a note twice, from two clicks, would put it in the memory twice.
    static IResult AlreadyAnswered()
    {
        return Results.Conflict(new { error = "This suggestion has already been answered." });
    }
}
