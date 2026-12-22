using Grubbling.Attention;

namespace Grubbling.Web;

// The Home page's "Needs attention" card: what to look at, and marking the problems as seen. Nothing here changes a device.
public static class AttentionEndpoints
{
    public static WebApplication MapAttentionEndpoints(this WebApplication app)
    {
        app.MapGet("/api/attention", GetAsync);
        app.MapPost("/api/attention/seen", SeenAsync);

        return app;
    }

    static async Task<IResult> GetAsync(AttentionBuilder builder, CancellationToken ct)
    {
        return Results.Ok(await builder.BuildAsync(ct));
    }

    // The problems shown so far are hidden. A new one shows again.
    static async Task<IResult> SeenAsync(AttentionStore store, TimeProvider time, CancellationToken ct)
    {
        await store.MarkSeenAsync(time.GetUtcNow(), ct);
        return Results.NoContent();
    }
}
