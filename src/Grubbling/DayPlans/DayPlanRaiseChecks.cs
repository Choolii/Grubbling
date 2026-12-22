namespace Grubbling.DayPlans;

// Checks one step of an adjustment that may only go up slowly (see AdjustmentRaise). The step may be at most one Step
// above the level before it, and that level must have lasted EveryMinutes. The level before is the step that ends where
// this one starts. Without one, it is the setting the device has now for a step that is already running, or else the
// setting the device goes back to. The AI writes the staircase, code holds it to the pace. Pure.
public static class DayPlanRaiseChecks
{
    // Returns why the step is struck, or null when it keeps the pace. start is the step's start as kept, so a step that is
    // already running starts now.
    public static string? Problem(AdjustmentFacts adjustment, DateTimeOffset start, decimal value, List<DayPlanStep> kept, DateTimeOffset nowUtc)
    {
        var raise = adjustment.Raise!;
        var before = kept.FirstOrDefault(other => other.EntityId == adjustment.EntityId && other.EndUtc == start);
        var level = before?.Value ?? LevelWithoutStep(adjustment, start, nowUtc);
        if (level is null)
        {
            return "The setting now is not known, so a slow raise cannot be checked.";
        }

        var rise = value - level.Value;
        if (rise <= 0)
        {
            return null;
        }

        if (rise > raise.Step)
        {
            return $"It raises {DayPlanText.Number(rise)} at once, but at most {DayPlanText.Number(raise.Step)} every {raise.EveryMinutes} minutes is allowed.";
        }

        return TooSoon(before, raise, nowUtc);
    }

    // A running step has moved its start to now, so it is longer than it looks. It is not held to the wait, or a new plan
    // made in the middle of a raise would strike the rest of it.
    static string? TooSoon(DayPlanStep? before, RaiseFacts raise, DateTimeOffset nowUtc)
    {
        if (before is null || before.StartUtc <= nowUtc)
        {
            return null;
        }

        var minutes = (int)(before.EndUtc - before.StartUtc).TotalMinutes;
        if (minutes >= raise.EveryMinutes)
        {
            return null;
        }

        return $"The step before lasts {minutes} minutes, but the setting may go up only every {raise.EveryMinutes} minutes.";
    }

    // A step that starts now goes on from the device as it is. A later step with a gap before it goes on from the setting
    // the device goes back to in that gap.
    static decimal? LevelWithoutStep(AdjustmentFacts adjustment, DateTimeOffset start, DateTimeOffset nowUtc)
    {
        if (start <= nowUtc)
        {
            return adjustment.CurrentSetting;
        }

        return adjustment.NormalValue ?? adjustment.CurrentSetting;
    }
}
