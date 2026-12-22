using Grubbling.Executor;

namespace Grubbling.DayPlans;

// Decides whether a day plan is made on this pass, and why. Pure: the caller passes in the last plan and the facts now.
public static class DayPlanDue
{
    // A plan is not made again sooner than this. A slow or failing AI is not asked on every pass.
    public static readonly TimeSpan Hold = TimeSpan.FromMinutes(15);

    // The reason of a plan made for new prices. The agents' "New prices came" event is not tied to a plan: it comes when a day
    // of prices appears (see NewPricesWatch), so a home with no adjustment hears about new prices too.
    public const string NewPricesReason = "New prices";

    // The reason the plan is made, shown in the log and on the page. Null when no plan is due on this pass.
    public static string? Reason(DayPlan? last, DayPlanFacts facts)
    {
        var reason = Wanted(last, facts);
        if (reason is null || IsHeld(facts))
        {
            return null;
        }

        return reason;
    }

    static string? Wanted(DayPlan? last, DayPlanFacts facts)
    {
        if (last is null)
        {
            return "First plan";
        }

        if (last.Day != facts.Today)
        {
            return "New day";
        }

        if (last.PriceFingerprint != facts.PriceFingerprint)
        {
            return NewPricesReason;
        }

        if (last.AdjustmentsKey != facts.AdjustmentsKey)
        {
            return "An adjustment changed";
        }

        if (facts.Watched is { } watched)
        {
            return $"Watched: {watched.Reason}";
        }

        if (facts.ChangedByHand is { } changed)
        {
            return $"Changed by hand: {changed.EntityId}";
        }

        // A plan the AI did not make changes nothing, so the AI is asked again, once the hold has passed.
        if (!last.FromAi)
        {
            return "Trying again";
        }

        return null;
    }

    // Only a plan made by this run holds the next one back. The first plan after a start is never held, so a restart
    // can always bring the plan up to date.
    static bool IsHeld(DayPlanFacts facts)
    {
        return facts.LastRunPlanUtc is { } madeUtc && facts.NowUtc - madeUtc < Hold;
    }
}

// The facts the due decision needs now. LastRunPlanUtc is null until this run has made a plan. Watched is the watch item
// that came true since the newest plan, or null when none did. ChangedByHand is an adjustment's device a person changed
// by hand since the newest plan, or null when none was.
public sealed record DayPlanFacts(
    DateTimeOffset NowUtc,
    DateOnly Today,
    string PriceFingerprint,
    string AdjustmentsKey,
    DateTimeOffset? LastRunPlanUtc,
    WatchEvent? Watched = null,
    ManualOverride? ChangedByHand = null);
