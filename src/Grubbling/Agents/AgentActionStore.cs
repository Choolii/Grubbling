using Grubbling.Settings;
using Grubbling.Storage;

namespace Grubbling.Agents;

// Keeps the agents' requests for approval in agent-actions.json. Register it as a singleton: the JsonFile inside holds the lock.
// Checking the limit and saving, and answering a request, are each one write, so two clicks cannot run an action twice.
public sealed class AgentActionStore(GrubblingSettings settings, TimeProvider timeProvider)
{
    const string FileName = "agent-actions.json";

    // The most requests one agent may have waiting. It must wait for the user before it asks again.
    public const int MaxPendingPerAgent = 3;

    // How long a request waits for the user before it expires and nothing runs.
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(30);

    // Answered and expired requests are kept this long, and dropped on the next save after that.
    public static readonly TimeSpan KeptAfterAnswer = TimeSpan.FromDays(30);

    readonly JsonFile<List<AgentActionRequest>> file = new(Path.Combine(settings.DataDirectory, FileName));

    // Null when no request has the id. The caller turns that into a 404.
    public async Task<AgentActionRequest?> GetAsync(string id, CancellationToken ct = default)
    {
        var all = await file.LoadAsync(ct);
        return all.FirstOrDefault(item => item.Id == id);
    }

    // Every request kept, answered ones too, so a new ask can be checked against what the user already said.
    public Task<List<AgentActionRequest>> ListAllAsync(CancellationToken ct = default)
    {
        return file.LoadAsync(ct);
    }

    // The requests that wait for the user, the one that expires soonest first. A request whose time is up is left out,
    // even before the minute pass has marked it expired.
    public async Task<List<AgentActionRequest>> ListPendingAsync(CancellationToken ct = default)
    {
        var now = timeProvider.GetUtcNow();
        var all = await file.LoadAsync(ct);

        return all
            .Where(item => item.Status == AgentActionStatus.Pending && item.ExpiresUtc > now)
            .OrderBy(item => item.ExpiresUtc)
            .ToList();
    }

    // False when the agent already has the most requests waiting. The check and the save are one write.
    public async Task<bool> AddAsync(AgentActionRequest request, CancellationToken ct = default)
    {
        var now = timeProvider.GetUtcNow();
        var added = false;

        await file.ChangeAsync(all =>
        {
            var waiting = all.Count(item => item.AgentId == request.AgentId && IsWaiting(item, now));
            if (waiting >= MaxPendingPerAgent)
            {
                return;
            }

            all.Add(request);
            added = true;
            DropOld(all);
        }, ct);

        return added;
    }

    // Answers a waiting request with approved or rejected. A request whose time is up becomes expired instead, and is not run.
    // The check and the answer are one write, so a second click finds it answered and does nothing.
    public async Task<AgentActionAnswer> AnswerAsync(string id, string status, CancellationToken ct = default)
    {
        var now = timeProvider.GetUtcNow();
        var answer = AgentActionAnswer.NotFound;

        await file.ChangeAsync(all =>
        {
            var request = all.FirstOrDefault(item => item.Id == id);
            if (request is null)
            {
                return;
            }

            if (request.Status != AgentActionStatus.Pending)
            {
                answer = AgentActionAnswer.NotWaiting;
                return;
            }

            if (request.ExpiresUtc <= now)
            {
                request.Status = AgentActionStatus.Expired;
                answer = AgentActionAnswer.Expired;
                return;
            }

            request.Status = status;
            request.AnsweredUtc = now;
            answer = AgentActionAnswer.Answered;
            DropOld(all);
        }, ct);

        return answer;
    }

    // Keeps what happened after an approval, so the Home page can show it.
    public Task SetOutcomeAsync(string id, string outcome, CancellationToken ct = default)
    {
        return file.ChangeAsync(all =>
        {
            var request = all.FirstOrDefault(item => item.Id == id);
            if (request is not null)
            {
                request.Outcome = outcome;
                request.FinishedUtc = timeProvider.GetUtcNow();
            }
        }, ct);
    }

    // Called at the start, before anything can be approved. A change from the chat that was approved but has no outcome was cut
    // off when the app stopped, and nothing will finish it.
    public Task CloseInterruptedAsync(string outcome, CancellationToken ct = default)
    {
        return file.ChangeAsync(all =>
        {
            foreach (var request in all.Where(item => MainAgent.Is(item.AgentId) && IsRunning(item)))
            {
                request.Outcome = outcome;
                request.FinishedUtc = timeProvider.GetUtcNow();
            }
        }, ct);
    }

    // Approved, and still being done.
    public static bool IsRunning(AgentActionRequest request)
    {
        return request.Status == AgentActionStatus.Approved && request.Outcome is null;
    }

    // Marks the waiting requests whose time is up as expired. The minute pass calls this, and nothing runs after it.
    // The file is written only when something has expired, so the minute pass does not write it every time.
    public async Task ExpireDueAsync(CancellationToken ct = default)
    {
        var now = timeProvider.GetUtcNow();
        var all = await file.LoadAsync(ct);
        if (!all.Any(item => item.Status == AgentActionStatus.Pending && item.ExpiresUtc <= now))
        {
            return;
        }

        await file.ChangeAsync(changed =>
        {
            foreach (var request in changed.Where(item => item.Status == AgentActionStatus.Pending && item.ExpiresUtc <= now))
            {
                request.Status = AgentActionStatus.Expired;
            }
        }, ct);
    }

    static bool IsWaiting(AgentActionRequest request, DateTimeOffset now)
    {
        return request.Status == AgentActionStatus.Pending && request.ExpiresUtc > now;
    }

    // Answered and expired requests older than the limit go. A waiting one stays however old it is.
    void DropOld(List<AgentActionRequest> all)
    {
        var cutoff = timeProvider.GetUtcNow() - KeptAfterAnswer;
        all.RemoveAll(item => item.Status != AgentActionStatus.Pending && item.CreatedUtc < cutoff);
    }
}

// What happened when a request was answered: it was answered now, it was not found, it was answered before, or its time was up.
public enum AgentActionAnswer
{
    Answered,

    NotFound,

    NotWaiting,

    Expired
}
