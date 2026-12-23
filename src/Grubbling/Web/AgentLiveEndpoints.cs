using Grubbling.Agents;

namespace Grubbling.Web;

// What an agent is doing in the chat right now, and the Stop button. The page asks often while an agent works, so this reads
// memory only and marks nothing as read.
public static class AgentLiveEndpoints
{
    public static WebApplication MapAgentLiveEndpoints(this WebApplication app)
    {
        app.MapGet("/api/agents/{id}/live", LiveNow);
        app.MapPost("/api/agents/{id}/live/stop", Stop);

        return app;
    }

    // An agent that works on a scheduled run is busy, but has no live run to show or stop.
    static IResult LiveNow(string id, LiveRuns lives, AgentQueue queue)
    {
        var live = lives.Find(id);
        return Results.Ok(new LiveView(
            queue.IsBusy(id),
            live is { StopAsked: false },
            live?.Items() ?? []));
    }

    // The run ends by itself after this, and its reply comes in the chat.
    static IResult Stop(string id, LiveRuns lives)
    {
        var live = lives.Find(id);
        if (live is null)
        {
            return Results.NotFound(new { error = "There is nothing to stop. The answer may have come just now." });
        }

        live.Stop();
        return Results.Accepted();
    }
}

public sealed record LiveView(bool Busy, bool CanStop, List<LiveItem> Items);
