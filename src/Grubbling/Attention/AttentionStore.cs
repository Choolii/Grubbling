using Grubbling.Settings;
using Grubbling.Storage;

namespace Grubbling.Attention;

// When the user last marked the problems on the Home page as seen. Problems from before then are not shown again.
// It also remembers which problems a notification was sent about. Kept in attention.json, so a restart does not bring them back.
public sealed class AttentionStore(GrubblingSettings settings)
{
    const string FileName = "attention.json";

    readonly JsonFile<AttentionData> file = new(Path.Combine(settings.DataDirectory, FileName));

    public async Task<DateTimeOffset?> SeenUtcAsync(CancellationToken ct = default)
    {
        var data = await file.LoadAsync(ct);
        return data.SeenUtc;
    }

    public Task<AttentionData> LoadAsync(CancellationToken ct = default)
    {
        return file.LoadAsync(ct);
    }

    public Task ChangeAsync(Action<AttentionData> change, CancellationToken ct = default)
    {
        return file.ChangeAsync(change, ct);
    }

    public Task MarkSeenAsync(DateTimeOffset nowUtc, CancellationToken ct = default)
    {
        return file.ChangeAsync(data => data.SeenUtc = nowUtc, ct);
    }
}

public sealed class AttentionData
{
    public DateTimeOffset? SeenUtc { get; set; }

    // The time of the newest problem the user was notified about, and when a notification was last tried (see ProblemNotifier).
    public DateTimeOffset? NotifiedUtc { get; set; }

    public DateTimeOffset? NotifyTriedUtc { get; set; }
}
