namespace Grubbling.Agents;

// Counts the different entities that became unavailable in the last ten minutes. Twenty of them is an outage, and it is said once.
// It is said again only after the count has stayed under twenty for thirty minutes. Only the watcher uses it, under its lock.
public sealed class OutageCounter
{
    public const int Limit = 20;

    public const int WindowMinutes = 10;

    static readonly TimeSpan Window = TimeSpan.FromMinutes(WindowMinutes);

    static readonly TimeSpan QuietTime = TimeSpan.FromMinutes(30);

    // The changes of the last ten minutes, oldest first, and how many of them each entity has. A device that flaps is one
    // entity, so it never makes an outage alone. The queue is emptied from the front, so it never grows beyond the window.
    readonly Queue<(string EntityId, DateTimeOffset Time)> recent = [];

    readonly Dictionary<string, int> changesOf = [];

    DateTimeOffset? publishedUtc;

    // The first change that found the count under the limit, since the count was last at the limit. It is read at a change,
    // so it is never earlier than the truth, and the quiet time is never shorter than it should be.
    DateTimeOffset? underSinceUtc;

    // Notes one entity that became unavailable. Returns the count when the outage is to be published now, or null.
    public int? NoteChange(string entityId, DateTimeOffset nowUtc)
    {
        Add(entityId, nowUtc);
        ForgetOlderThanWindow(nowUtc);

        var count = changesOf.Count;
        if (count < Limit)
        {
            underSinceUtc ??= nowUtc;
            return null;
        }

        var quiet = underSinceUtc is { } since && nowUtc - since >= QuietTime;
        var mayPublish = publishedUtc is null || quiet;
        underSinceUtc = null;
        if (!mayPublish)
        {
            return null;
        }

        publishedUtc = nowUtc;
        return count;
    }

    void Add(string entityId, DateTimeOffset nowUtc)
    {
        recent.Enqueue((entityId, nowUtc));
        changesOf[entityId] = changesOf.GetValueOrDefault(entityId) + 1;
    }

    void ForgetOlderThanWindow(DateTimeOffset nowUtc)
    {
        while (recent.Count > 0 && nowUtc - recent.Peek().Time > Window)
        {
            var old = recent.Dequeue();
            if (changesOf[old.EntityId] == 1)
            {
                changesOf.Remove(old.EntityId);
                continue;
            }

            changesOf[old.EntityId]--;
        }
    }
}
