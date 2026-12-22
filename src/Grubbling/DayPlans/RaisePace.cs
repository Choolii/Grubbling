using Grubbling.Rules;

namespace Grubbling.DayPlans;

// Holds a device to its raise pace at the moment it is set. The plan is a staircase, but a step can be missed: a guard ended
// it, the app was restarted, or the AI did not answer. The next step is then a jump, so it is climbed to instead. Pure.
public static class RaisePace
{
    // The passes are a minute apart and not exactly on time, so a wait may be this much short.
    static readonly TimeSpan Slack = TimeSpan.FromMinutes(1);

    // The setting to go to now, on the way to target. level is the setting the device has. needed is a setting the device
    // must have now, such as hot water in time for the morning. It comes before the pace.
    public static decimal Next(decimal target, decimal? level, AdjustmentRaise? raise, DateTimeOffset? raisedUtc, DateTimeOffset nowUtc, decimal? needed = null)
    {
        if (raise is null || level is not { } from || target <= from)
        {
            return target;
        }

        var tooSoon = raisedUtc is { } raised && nowUtc - raised < TimeSpan.FromMinutes(raise.EveryMinutes) - Slack;
        var next = tooSoon ? from : Math.Min(target, from + raise.Step);
        return needed is { } least ? Math.Max(next, Math.Min(target, least)) : next;
    }
}
