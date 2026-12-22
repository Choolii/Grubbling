namespace Grubbling.Executor;

// Decides which local-time window the time rules are checked against on each tick. Pure: the caller passes the time in.
public sealed class TickWindow
{
    // A tick may not look further back than this. After a stall, such as a suspended Raspberry Pi, a 06:30 rule must
    // not fire at 08:30. The same limit applies to planned actions, so both kinds of late action are treated alike.
    public static readonly TimeSpan MaxStall = TimeSpan.FromMinutes(15);

    DateTime? lastLocal;

    // Returns the window (From, To] to check, or null when there is nothing to check. That is the case when no
    // zone is known yet, and on the very first tick, which only sets the starting point. The starting point only
    // moves forward. After a DST fall-back the clock goes back an hour, and a rule must not fire a second time.
    public (DateTime From, DateTime To)? Advance(DateTime? nowLocal)
    {
        // No zone yet. The last time stays where it is, so nothing is lost or repeated when the zone arrives.
        if (nowLocal is null)
        {
            return null;
        }

        var now = nowLocal.Value;
        if (lastLocal is null)
        {
            lastLocal = now;
            return null;
        }

        var last = lastLocal.Value;
        var from = Later(last, now - MaxStall);

        if (now > last)
        {
            lastLocal = now;
        }

        return (from, now);
    }

    static DateTime Later(DateTime first, DateTime second)
    {
        return first > second ? first : second;
    }
}
