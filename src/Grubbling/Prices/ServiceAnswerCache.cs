using System.Text.Json;

namespace Grubbling.Prices;

// The answer of one price service call. Failed is true when the call did not reach an answer, such as when the service
// refused it because tomorrow's prices are not out yet, or Home Assistant could not be reached. Json is null then.
public sealed record ServiceAnswer(JsonElement? Json, bool Failed);

// Keeps the service answers of the current local day for ten minutes, failures included. The planner reads the prices
// every minute, and a service can fetch from the internet, so the same call is not repeated on every pass. The cache holds
// one day only: when the day changes, the old answers are dropped, so it never grows. A singleton, because the feed that
// uses it is created again for every pass.
public sealed class ServiceAnswerCache(TimeProvider timeProvider)
{
    static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    readonly object gate = new();

    DateOnly day;
    Dictionary<string, Remembered> answers = new();

    // The answer for this call on this day, or null when it is not there or too old. Today is the day of the pass,
    // not the day the call asks about, so tomorrow's answers are kept with today's.
    public ServiceAnswer? Get(DateOnly today, string call)
    {
        lock (gate)
        {
            if (today != day || !answers.TryGetValue(call, out var remembered))
            {
                return null;
            }

            if (timeProvider.GetUtcNow() - remembered.AtUtc >= Lifetime)
            {
                return null;
            }

            return remembered.Answer;
        }
    }

    public void Put(DateOnly today, string call, ServiceAnswer answer)
    {
        lock (gate)
        {
            if (today != day)
            {
                day = today;
                answers = new Dictionary<string, Remembered>();
            }

            answers[call] = new Remembered(Copy(answer), timeProvider.GetUtcNow());
        }
    }

    // A JSON element is only valid while its document lives, so the answer keeps its own copy.
    static ServiceAnswer Copy(ServiceAnswer answer)
    {
        return answer.Json is { } json ? new ServiceAnswer(json.Clone(), answer.Failed) : answer;
    }

    sealed record Remembered(ServiceAnswer Answer, DateTimeOffset AtUtc);
}
