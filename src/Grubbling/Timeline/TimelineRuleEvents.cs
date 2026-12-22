using Grubbling.Checks;
using Grubbling.Executor;
using Grubbling.Planner;
using Grubbling.Rules;

namespace Grubbling.Timeline;

// Each rule run is one firing, or a time rule that did not run. A firing says whether its devices followed. A device that
// was not judged, such as a notification, is shown as not judged, never as followed.
public static class TimelineRuleEvents
{
    public static List<TimelineEvent> From(
        IEnumerable<RuleRun> runs,
        List<Instruction> instructions,
        TimeZoneInfo zone,
        Dictionary<string, string?> names)
    {
        var summaries = instructions.ToDictionary(instruction => instruction.Id, instruction => instruction.Summary ?? instruction.Text);
        return runs.Select(run => Of(run, summaries, zone, names)).ToList();
    }

    static TimelineEvent Of(RuleRun run, Dictionary<string, string> summaries, TimeZoneInfo zone, Dictionary<string, string?> names)
    {
        var summary = summaries.GetValueOrDefault(run.InstructionId) ?? "a rule";
        var entityId = run.Actions.Select(action => action.EntityId).FirstOrDefault(id => id is not null);

        if (run.Missed)
        {
            return new TimelineEvent
            {
                TimeUtc = run.FiredUtc,
                Type = TimelineTypes.Rule,
                Title = $"Rule did not run: {summary}",
                Why = $"It should have run at {PlanText.Clock(run.FiredUtc, zone)} and did not.",
                EntityId = entityId,
                InstructionId = run.InstructionId,
                Tint = TimelineTints.Bad
            };
        }

        if (run.BlockedBy is { } blockedBy)
        {
            return new TimelineEvent
            {
                TimeUtc = run.FiredUtc,
                Type = TimelineTypes.Rule,
                Title = $"Preview blocked: {summary}",
                Why = blockedBy,
                InstructionId = run.InstructionId,
                Tint = TimelineTints.Neutral
            };
        }

        return new TimelineEvent
        {
            TimeUtc = run.FiredUtc,
            Type = TimelineTypes.Rule,
            Title = run.DryRun ? $"Rule preview: {summary}" : $"Rule fired: {summary}",
            Why = run.DryRun ? "Home Assistant would have run these actions." : WhyOf(run),
            EntityId = entityId,
            InstructionId = run.InstructionId,
            Details = run.Actions.Select(action => ActionDetail(action, names, run.DryRun)).ToList(),
            Tint = TintOf(run)
        };
    }

    // "1 of 2 device actions followed." An action that was not judged is left out of both numbers.
    static string WhyOf(RuleRun run)
    {
        var judged = Judged(run);
        if (judged.Count == 0)
        {
            return "Its actions were not judged.";
        }

        var followed = judged.Count(action => action.Followed == true);
        var word = judged.Count == 1 ? "action" : "actions";
        return $"{followed} of {judged.Count} device {word} followed.";
    }

    static string TintOf(RuleRun run)
    {
        var judged = Judged(run);
        if (judged.Count == 0)
        {
            return TimelineTints.Neutral;
        }

        return judged.All(action => action.Followed == true) ? TimelineTints.Good : TimelineTints.Bad;
    }

    static List<RuleRunAction> Judged(RuleRun run)
    {
        return run.Actions.Where(action => action.Followed is not null).ToList();
    }

    // One line per action: "turn on Floor heating: followed", or what the device was instead.
    static LogDetail ActionDetail(RuleRunAction action, Dictionary<string, string?> names, bool dryRun)
    {
        var what = TimelineWords.ActionOf(action.Service, action.EntityId, names);
        return new LogDetail("Action", dryRun ? $"Would {what}" : $"{what}: {ResultOf(action)}");
    }

    static string ResultOf(RuleRunAction action)
    {
        return action.Followed switch
        {
            true => "followed",
            false => $"did not follow, it is {action.Actual ?? "unknown"}",
            null => "not judged"
        };
    }
}
