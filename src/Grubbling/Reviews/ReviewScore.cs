using System.Globalization;
using Grubbling.DayPlans;

namespace Grubbling.Reviews;

// The one-line score of a day or a week, made by code. Pure.
public static class ReviewScore
{
    public static string Line(
        List<GoalReview> goals,
        List<RuleReview> rules,
        List<ReviewProblem> problems,
        int limitHits = 0,
        IReadOnlyList<AdjustmentReview>? adjustments = null)
    {
        var parts = new List<string>();
        AddGoals(parts, goals);
        AddRules(parts, rules);
        AddLimits(parts, limitHits);
        AddLowerings(parts, adjustments ?? []);
        AddSaved(parts, goals);
        AddProblems(parts, problems);

        return string.Join(" · ", parts);
    }

    // A rule is missed when it did not run on time, or when a device did not follow one of its actions.
    public static bool WasMissed(RuleReview rule)
    {
        return rule.Missed || rule.Actions.Any(action => action.Followed == false);
    }

    // The sum of the savings that are known. Null when no goal has one, so nothing is shown as a saving.
    public static decimal? SavedTotal(IEnumerable<GoalReview> goals)
    {
        var known = goals.Where(goal => goal.Saved is not null).ToList();
        if (known.Count == 0)
        {
            return null;
        }

        return known.Sum(goal => goal.Saved!.Value);
    }

    // The currency of the savings. The unit is per kWh and the saving is in its currency, so "/kWh" is dropped.
    public static string? SavedUnit(IEnumerable<GoalReview> goals)
    {
        var unit = goals.FirstOrDefault(goal => goal.Saved is not null)?.Unit;
        if (unit is null)
        {
            return null;
        }

        return unit.Replace("/kWh", string.Empty, StringComparison.OrdinalIgnoreCase).Trim();
    }

    static void AddGoals(List<string> parts, List<GoalReview> goals)
    {
        if (goals.Count == 0)
        {
            return;
        }

        var met = goals.Count(goal => goal.Met);
        parts.Add($"{met} of {goals.Count} goals met");
    }

    // A rule counts as judged when it was missed, or when one of its devices was checked. A rule that was not judged, such as a
    // dry run or a notification, is left out of the count, so it never shows as followed.
    static void AddRules(List<string> parts, List<RuleReview> rules)
    {
        var judged = rules.Where(IsJudged).ToList();
        if (judged.Count == 0)
        {
            if (rules.Count > 0)
            {
                parts.Add($"{rules.Count} {Plural(rules.Count, "rule", "rules")} not judged");
            }

            return;
        }

        var followed = judged.Count(rule => !WasMissed(rule));
        parts.Add($"{followed} of {judged.Count} {Plural(judged.Count, "rule", "rules")} followed");
    }

    static bool IsJudged(RuleReview rule)
    {
        return rule.Missed || rule.Actions.Any(action => action.Followed is not null);
    }

    // A limit that stepped in is worth a glance, because it means a device was left on longer than the user allowed.
    static void AddLimits(List<string> parts, int limitHits)
    {
        if (limitHits == 0)
        {
            return;
        }

        parts.Add($"{limitHits} {Plural(limitHits, "limit", "limits")} stepped in");
    }

    // The lowerings by the day plan, with the coldest guard reading and how many ended early. Only when there were lowerings.
    static void AddLowerings(List<string> parts, IReadOnlyList<AdjustmentReview> lowerings)
    {
        if (lowerings.Count == 0)
        {
            return;
        }

        var details = new List<string> { $"{lowerings.Count} {Plural(lowerings.Count, "lowering", "lowerings")}" };
        if (Coldest(lowerings) is { } coldest)
        {
            details.Add($"coldest {DayPlanText.Degrees(coldest)}");
        }

        var early = lowerings.Count(item => item.How == AdjustmentHow.EndedEarly);
        if (early > 0)
        {
            details.Add($"{early} ended early");
        }

        parts.Add(string.Join(", ", details));
    }

    // The coldest reading of any guard sensor across the lowerings. Null when none of them had a reading.
    static decimal? Coldest(IReadOnlyList<AdjustmentReview> lowerings)
    {
        var readings = lowerings
            .Where(item => item.LowestGuard is not null)
            .Select(item => item.LowestGuard!.Value)
            .ToList();

        return readings.Count == 0 ? null : readings.Min();
    }

    static void AddSaved(List<string> parts, List<GoalReview> goals)
    {
        if (SavedTotal(goals) is not { } saved)
        {
            return;
        }

        var amount = saved.ToString("0.00", CultureInfo.InvariantCulture);
        var unit = SavedUnit(goals);
        parts.Add(unit is null ? $"{amount} saved" : $"{amount} {unit} saved");
    }

    static void AddProblems(List<string> parts, List<ReviewProblem> problems)
    {
        if (problems.Count == 0)
        {
            parts.Add("no problems");
            return;
        }

        parts.Add($"{problems.Count} {Plural(problems.Count, "problem", "problems")}");
    }

    static string Plural(int count, string one, string many)
    {
        return count == 1 ? one : many;
    }
}
