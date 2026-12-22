using Grubbling.HomeModel;

namespace Grubbling.Web;

// The handbooks over HTTP: list, make, change and delete them, and add or remove the lines to keep in mind. Nothing here
// changes a device. The day plan, the drafter and the agents read the handbooks on their next run.
public static class HandbookEndpoints
{
    public static WebApplication MapHandbookEndpoints(this WebApplication app)
    {
        app.MapGet("/api/handbooks", ListAsync);
        app.MapPost("/api/handbooks", CreateAsync);
        app.MapPut("/api/handbooks/{id}", UpdateAsync);
        app.MapDelete("/api/handbooks/{id}", DeleteAsync);
        app.MapPost("/api/handbooks/{id}/notes", AddNoteAsync);
        app.MapDelete("/api/handbooks/{id}/notes/{noteId}", DeleteNoteAsync);

        return app;
    }

    static async Task<IResult> ListAsync(HandbookStore handbooks, CancellationToken ct)
    {
        var all = await handbooks.ListAsync(ct);
        return Results.Ok(all.OrderBy(handbook => handbook.Name, StringComparer.OrdinalIgnoreCase).ToList());
    }

    static async Task<IResult> CreateAsync(HandbookRequest? body, HandbookStore handbooks, StateCache states, CancellationToken ct)
    {
        var problem = ProblemOf(body, states);
        if (problem is not null)
        {
            return problem;
        }

        var handbook = await handbooks.CreateAsync(body!.Name!, PartsOf(body), ct);
        return Results.Ok(handbook);
    }

    static async Task<IResult> UpdateAsync(string id, HandbookRequest? body, HandbookStore handbooks, StateCache states, CancellationToken ct)
    {
        var problem = ProblemOf(body, states);
        if (problem is not null)
        {
            return problem;
        }

        if (!await handbooks.UpdateAsync(id, body!.Name!, PartsOf(body), ct))
        {
            return NoHandbook(id);
        }

        return Results.Ok(await handbooks.GetAsync(id, ct));
    }

    static async Task<IResult> DeleteAsync(string id, HandbookStore handbooks, CancellationToken ct)
    {
        return await handbooks.DeleteAsync(id, ct) ? Results.NoContent() : NoHandbook(id);
    }

    static async Task<IResult> AddNoteAsync(string id, TextRequest? body, HandbookStore handbooks, CancellationToken ct)
    {
        var problem = HandbookChecks.NoteProblem(body?.Text);
        if (problem is not null)
        {
            return Refused(problem);
        }

        if (await handbooks.GetAsync(id, ct) is null)
        {
            return NoHandbook(id);
        }

        var note = await handbooks.AddNoteAsync(id, body!.Text!, HandbookNoteFrom.User, ct);
        return note is null ? Refused($"A handbook has at most {Handbook.MaxNotes} lines. Remove one first.") : Results.Ok(note);
    }

    static async Task<IResult> DeleteNoteAsync(string id, string noteId, HandbookStore handbooks, CancellationToken ct)
    {
        return await handbooks.DeleteNoteAsync(id, noteId, ct) ? Results.NoContent() : NoHandbook(id);
    }

    // The checks of a handbook, against the entities the home has now. Null when it is fine.
    static IResult? ProblemOf(HandbookRequest? body, StateCache states)
    {
        if (body is null)
        {
            return Refused("A handbook needs a name and its parts.");
        }

        var handbook = new Handbook { Name = body.Name?.Trim() ?? string.Empty, Parts = PartsOf(body) };
        var findings = HandbookChecks.Check(handbook, entityId => states.Get(entityId) is not null);
        return findings.Problems.Count == 0 ? null : Refused(string.Join(" ", findings.Problems));
    }

    static List<HandbookPart> PartsOf(HandbookRequest body)
    {
        return (body.Parts ?? [])
            .Select(part => new HandbookPart { EntityId = part.EntityId?.Trim() ?? string.Empty, Role = part.Role ?? HandbookRoles.Other })
            .ToList();
    }

    static IResult NoHandbook(string id)
    {
        return Results.NotFound(new { error = $"No handbook with id '{id}'." });
    }

    static IResult Refused(string problem)
    {
        return Results.BadRequest(new { error = problem });
    }
}

public sealed record HandbookRequest(string? Name, List<HandbookPartRequest>? Parts);

public sealed record HandbookPartRequest(string? EntityId, string? Role);
