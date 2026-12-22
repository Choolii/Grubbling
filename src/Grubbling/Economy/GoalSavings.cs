using Grubbling.Checks;

namespace Grubbling.Economy;

// What the goals saved over some days, from their checks: each check says what its run saved against running at an
// average time in its window (see RunSaving). A dry run check is left out, because Grubbling switched nothing then.
// A check without a figure is counted, so the page can say how many are missing. Pure.
public static class GoalSavings
{
    public static GoalSavingsView Of(List<GoalCheck> checks, Dictionary<string, string> names)
    {
        var real = checks.Where(check => !check.DryRun).ToList();
        var goals = real
            .GroupBy(check => check.InstructionId)
            .Select(group => GoalOf(group.Key, group.ToList(), names))
            .OrderByDescending(goal => goal.Saved ?? 0m)
            .ToList();

        var known = real.Where(check => check.Saved is not null).ToList();
        decimal? saved = known.Count == 0 ? null : known.Sum(check => check.Saved!.Value);
        return new GoalSavingsView(saved, real.Count, real.Count - known.Count, goals);
    }

    static GoalSaving GoalOf(string instructionId, List<GoalCheck> checks, Dictionary<string, string> names)
    {
        var known = checks.Where(check => check.Saved is not null).ToList();
        decimal? saved = known.Count == 0 ? null : known.Sum(check => check.Saved!.Value);
        var name = names.GetValueOrDefault(instructionId) ?? instructionId;
        return new GoalSaving(instructionId, name, saved, checks.Count, checks.Count - known.Count);
    }
}

// Saved is null when no check has a figure. WithoutFigure counts the checks that could not say what they saved.
public sealed record GoalSavingsView(decimal? Saved, int Checks, int WithoutFigure, List<GoalSaving> PerGoal);

public sealed record GoalSaving(string InstructionId, string Name, decimal? Saved, int Checks, int WithoutFigure);
