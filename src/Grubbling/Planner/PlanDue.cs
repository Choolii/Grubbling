namespace Grubbling.Planner;

// Decides whether one goal is planned on this pass. Pure: the caller passes in the last plan and its key, the key that
// the goal has now, and the facts about the home right now.
public static class PlanDue
{
    public static bool Decide(GoalPlan? previous, string? previousKey, string key, PlanFacts facts)
    {
        // Never planned, or the last try failed.
        if (previous is null)
        {
            return true;
        }

        // A device left on with no turn_off would stay on. That cannot wait for prices or for the next day.
        if (facts.TurnOffMissing)
        {
            return true;
        }

        // A waiting window's fallback must start on time, even when the prices are still missing.
        if (previous.RetryAtUtc is { } retryAt && retryAt <= facts.NowUtc)
        {
            return true;
        }

        // Prices that vanish for a moment must not throw away a plan that was made with prices. The plan is kept until
        // the prices come back, and then the new prices make the goal be planned again.
        if (facts.PricesLost && previous.HadPrices)
        {
            return false;
        }

        return previousKey != key;
    }
}
