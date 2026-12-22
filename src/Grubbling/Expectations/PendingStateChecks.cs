using Grubbling.Executor;

namespace Grubbling.Expectations;

// The calls waiting for their state check, a couple of minutes after they ran. Kept in memory and read by the executor
// tick, like the rule checks. A newer call to the same device replaces the older one's check, because the device is
// expected to show the newer call's result, such as a run switched off before its start was checked.
public sealed class PendingStateChecks
{
    readonly object gate = new();
    readonly List<PendingStateCheck> waiting = [];

    public void Add(PendingStateCheck check)
    {
        lock (gate)
        {
            waiting.RemoveAll(item => IsSameThing(item.Expected, check.Expected));
            waiting.Add(check);
        }
    }

    // Removes and returns the checks that are due. The others keep waiting.
    public List<PendingStateCheck> TakeDue(DateTimeOffset nowUtc)
    {
        lock (gate)
        {
            var due = waiting.Where(item => item.DueUtc <= nowUtc).ToList();
            waiting.RemoveAll(item => item.DueUtc <= nowUtc);
            return due;
        }
    }

    // A mode and a setting of one device are checked apart, so a run's start checks both its mode and its setting.
    static bool IsSameThing(ExpectedState one, ExpectedState other)
    {
        return one.EntityId == other.EntityId && (one.Mode is null) == (other.Mode is null);
    }
}

// One call to check: what it asked for, what the device should show, and when to look. IsRetry is true for the second
// try, which is not tried again.
public sealed record PendingStateCheck(ActionRequest Request, ExpectedState Expected, DateTimeOffset DueUtc, bool IsRetry);
