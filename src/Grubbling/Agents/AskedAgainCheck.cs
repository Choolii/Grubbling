using System.Globalization;
using Grubbling.Reviews;

namespace Grubbling.Agents;

// Stops an agent from asking the user again about what the user is already deciding: the same entity and service while a
// request still waits, or a request the user rejected in the last 30 days. It reads the requests of every agent, since the
// user is asked once, whichever agent asks.
public sealed class AskedAgainCheck(AgentActionStore requests, TimeProvider timeProvider)
{
    // Null when the agent may ask. Otherwise the sentence the AI reads, which says why it may not.
    public async Task<string?> ProblemAsync(string entityId, string service, TimeZoneInfo zone, CancellationToken ct)
    {
        var all = await requests.ListAllAsync(ct);
        return AskedAgainRules.Problem(all, entityId, service, timeProvider.GetUtcNow(), zone);
    }
}

// The pure part of AskedAgainCheck, so the rules can be tested without a store.
public static class AskedAgainRules
{
    // A rejected request is kept this long (see AgentActionStore), so the check looks no further back than that.
    public const int RejectedDays = 30;

    // Null when a new ask may be made. The waiting check comes first, since it is the one the user can act on now.
    public static string? Problem(IReadOnlyList<AgentActionRequest> all, string entityId, string service, DateTimeOffset now, TimeZoneInfo zone)
    {
        var sameAsks = SameAsks(all, entityId, service);
        if (AnyWaiting(sameAsks, now))
        {
            return $"A request for {entityId} is already waiting for the user.";
        }

        var rejectedOn = LastRejectionDay(sameAsks, now, zone);
        if (rejectedOn is null)
        {
            return null;
        }

        return $"The user said no to this on {rejectedOn}, so do not ask again yet.";
    }

    static List<AgentActionRequest> SameAsks(IReadOnlyList<AgentActionRequest> all, string entityId, string service)
    {
        var matches = new List<AgentActionRequest>();
        foreach (var request in all)
        {
            if (request.EntityId == entityId && request.Service == service)
            {
                matches.Add(request);
            }
        }

        return matches;
    }

    static bool AnyWaiting(List<AgentActionRequest> requests, DateTimeOffset now)
    {
        foreach (var request in requests)
        {
            if (request.Status == AgentActionStatus.Pending && request.ExpiresUtc > now)
            {
                return true;
            }
        }

        return false;
    }

    // The local day of the newest rejection in the window, as yyyy-MM-dd. Null when there is none.
    static string? LastRejectionDay(List<AgentActionRequest> requests, DateTimeOffset now, TimeZoneInfo zone)
    {
        var cutoff = now - TimeSpan.FromDays(RejectedDays);
        DateTimeOffset? newest = null;
        foreach (var request in requests)
        {
            if (request.Status != AgentActionStatus.Rejected || request.AnsweredUtc is not { } answered || answered < cutoff)
            {
                continue;
            }

            if (newest is null || answered > newest)
            {
                newest = answered;
            }
        }

        if (newest is null)
        {
            return null;
        }

        var day = ReviewClock.LocalDay(newest.Value, zone);
        return day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }
}
