using System.Collections.Concurrent;

namespace Grubbling.Checks;

// Remembers the deadlines whose history could not be read, so the warning is written once per deadline instead of on
// every pass. A pass runs every minute, so an empty history would otherwise fill the log. The runner is transient, so
// the memory lives here, in a singleton. It is kept in RAM only: a restart may warn once more, which is fine.
public sealed class HistoryWarnings
{
    readonly ConcurrentDictionary<string, DateTimeOffset> warned = new();

    // True the first time a deadline is reported, and false on every later pass.
    public bool TryMark(string instructionId, DateTimeOffset deadlineUtc)
    {
        return warned.TryAdd(Key(instructionId, deadlineUtc), deadlineUtc);
    }

    // Forgets the deadlines older than oldestUtc. The checks no longer look at them, so the memory stays small.
    public void ForgetBefore(DateTimeOffset oldestUtc)
    {
        var old = warned.Where(pair => pair.Value < oldestUtc).Select(pair => pair.Key).ToList();
        foreach (var key in old)
        {
            warned.TryRemove(key, out _);
        }
    }

    static string Key(string instructionId, DateTimeOffset deadlineUtc)
    {
        return $"{instructionId}|{deadlineUtc.UtcTicks}";
    }
}
