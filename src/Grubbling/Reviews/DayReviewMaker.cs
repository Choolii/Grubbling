using Grubbling.Checks;
using Grubbling.DayPlans;
using Grubbling.Executor;
using Grubbling.Rules;
using Grubbling.Switches;

namespace Grubbling.Reviews;

// Writes down one local day from what is already stored. Pure: the caller passes in the stored records.
public static class DayReviewMaker
{
    public static DayReview Make(DateOnly day, TimeZoneInfo zone, ReviewSources sources, DateTimeOffset nowUtc)
    {
        var goals = GoalsOn(day, zone, sources);
        var rules = RulesOn(day, zone, sources);
        var problems = ProblemsOn(day, zone, sources.Entries);
        var limitHits = LimitHitsOn(day, zone, sources);
        var adjustments = AdjustmentReviews.On(day, zone, sources.AdjustmentChecks, sources.Instructions, sources.DeviceNames);

        return new DayReview
        {
            Day = day,
            Goals = goals,
            Rules = rules,
            ManualChanges = ManualChangesOn(day, zone, sources.Entries),
            Problems = problems,
            LongRuns = LongRuns.On(day, zone, sources.Switches, sources.Instructions, sources.DeviceNames),
            LimitHits = limitHits,
            Adjustments = adjustments,
            Score = ReviewScore.Line(goals, rules, problems, limitHits.Values.Sum(), adjustments),
            CreatedUtc = nowUtc
        };
    }

    // Each time a limit turned a device off on the day, counted per limit. A limit is found by its rule, not by its name.
    static Dictionary<string, int> LimitHitsOn(DateOnly day, TimeZoneInfo zone, ReviewSources sources)
    {
        var limitIds = sources.Instructions
            .Where(instruction => RuleLimit.Of(instruction.Rule) is not null)
            .Select(instruction => instruction.Id)
            .ToHashSet();

        return sources.Switches
            .Where(item => item.State == SwitchReading.Off)
            .Where(item => item.Cause.InstructionId is { } id && limitIds.Contains(id))
            .Where(item => ReviewClock.LocalDay(item.TimeUtc, zone) == day)
            .GroupBy(item => item.Cause.InstructionId!)
            .ToDictionary(group => group.Key, group => group.Count());
    }

    // A goal belongs to the day its deadline falls on, in the home's zone.
    static List<GoalReview> GoalsOn(DateOnly day, TimeZoneInfo zone, ReviewSources sources)
    {
        return sources.Checks
            .Where(check => ReviewClock.LocalDay(check.DeadlineUtc, zone) == day)
            .OrderBy(check => check.DeadlineUtc)
            .Select(check => GoalReviewOf(check, sources.DeviceNames))
            .ToList();
    }

    static GoalReview GoalReviewOf(GoalCheck check, Dictionary<string, string?> names)
    {
        return new GoalReview
        {
            InstructionId = check.InstructionId,
            EntityId = check.EntityId,
            Name = names.GetValueOrDefault(check.EntityId),
            Met = check.Met,
            RanHours = check.RanHours,
            NeededHours = check.NeededHours,
            OneRun = check.OneRun,
            LongestRunHours = check.LongestRunHours,
            Cost = check.Cost,
            AveragePrice = check.AveragePrice,
            BestAveragePrice = check.BestAveragePrice,
            WindowAveragePrice = check.WindowAveragePrice,
            Saved = check.Saved,
            Unit = check.Unit,
            Overridden = check.Overridden,
            Failures = check.Failures,
            DryRun = check.DryRun
        };
    }

    // A rule run belongs to the day it fired on, or for a missed run, the day it should have run.
    static List<RuleReview> RulesOn(DateOnly day, TimeZoneInfo zone, ReviewSources sources)
    {
        var summaries = sources.Instructions.ToDictionary(instruction => instruction.Id, instruction => instruction.Summary);

        return sources.Runs
            .Where(run => ReviewClock.LocalDay(run.FiredUtc, zone) == day)
            .OrderBy(run => run.FiredUtc)
            .Select(run => new RuleReview
            {
                InstructionId = run.InstructionId,
                Summary = summaries.GetValueOrDefault(run.InstructionId),
                FiredUtc = run.FiredUtc,
                Missed = run.Missed,
                Actions = run.Actions
                    .Select(action => new RuleActionReview(action.Service, action.EntityId, action.Followed))
                    .ToList()
            })
            .ToList();
    }

    static List<ReviewProblem> ProblemsOn(DateOnly day, TimeZoneInfo zone, List<LogEntry> entries)
    {
        var messages = entries
            .Where(entry => entry.Kind is LogKinds.Warning or LogKinds.Failed)
            .Where(entry => ReviewClock.LocalDay(entry.TimeUtc, zone) == day)
            .Select(entry => entry.Message);

        return ReviewProblems.Merge(messages);
    }

    // Counts the user's changes by hand, per device. The log writes one override entry for each.
    static Dictionary<string, int> ManualChangesOn(DateOnly day, TimeZoneInfo zone, List<LogEntry> entries)
    {
        return entries
            .Where(entry => entry.Kind == LogKinds.Override && entry.EntityId is not null)
            .Where(entry => ReviewClock.LocalDay(entry.TimeUtc, zone) == day)
            .GroupBy(entry => entry.EntityId!)
            .ToDictionary(group => group.Key, group => group.Count());
    }
}
