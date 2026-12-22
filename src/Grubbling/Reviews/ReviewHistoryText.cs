namespace Grubbling.Reviews;

// The history the drafting prompt sees: one line per device with goal checks or rule runs in the last 14 days, then the
// last AI notes. Built by code from the stored reviews, never by the AI. Pure.
public static class ReviewHistoryText
{
    public const int WindowDays = 14;

    // The whole section stays under this many characters, so drafting does not grow with the history.
    public const int MaxLength = 1500;

    public const int NoteCount = 3;

    // What the prompt says when there is no history yet, so the section never reads as an empty heading.
    public const string NothingYet = "Nothing has been checked or run in the last 14 days yet.";

    public static string Build(List<DayReview> days, DateOnly today)
    {
        var earliest = today.AddDays(-WindowDays);
        var recent = days.Where(day => day.Day >= earliest && day.Day < today).ToList();

        var lines = DeviceLines(recent).ToList();
        var notes = NoteLines(recent).ToList();
        if (notes.Count > 0)
        {
            lines.Add("Notes from the last days:");
            lines.AddRange(notes);
        }

        if (lines.Count == 0)
        {
            return NothingYet;
        }

        var text = string.Join("\n", lines);
        return text.Length <= MaxLength ? text : text[..MaxLength];
    }

    static IEnumerable<string> DeviceLines(List<DayReview> days)
    {
        var goalDevices = days.SelectMany(day => day.Goals.Select(goal => goal.EntityId));
        var ruleDevices = days.SelectMany(day => day.Rules.SelectMany(rule => rule.Actions.Select(action => action.EntityId)));

        return goalDevices
            .Concat(ruleDevices)
            .OfType<string>()
            .Distinct()
            .Order(StringComparer.Ordinal)
            .Select(entity => DeviceLine(entity, days))
            .OfType<string>();
    }

    // Example: - switch.test_dishwasher: 7 of 7 deadlines met, in one go, changed by hand 2 times
    static string? DeviceLine(string entity, List<DayReview> days)
    {
        var segments = new List<string>();
        AddGoalSegment(segments, entity, days);
        AddRuleSegment(segments, entity, days);

        var byHand = days.Sum(day => day.ManualChanges.GetValueOrDefault(entity));
        if (byHand > 0)
        {
            segments.Add($"changed by hand {byHand} {Times(byHand)}");
        }

        if (segments.Count == 0)
        {
            return null;
        }

        return $"- {entity}: {string.Join(", ", segments)}";
    }

    static void AddGoalSegment(List<string> segments, string entity, List<DayReview> days)
    {
        var goals = days.SelectMany(day => day.Goals).Where(goal => goal.EntityId == entity).ToList();
        if (goals.Count == 0)
        {
            return;
        }

        var met = goals.Count(goal => goal.Met);
        var segment = $"{met} of {goals.Count} deadlines met";

        if (goals.Any(goal => goal.OneRun))
        {
            segment += ", in one go";
        }

        var missed = goals.Where(goal => !goal.Met).ToList();
        if (missed.Count > 0)
        {
            var noRun = missed.Count(goal => goal.RanHours == 0);
            segment += $", missed {missed.Count} {Times(missed.Count)}";
            if (noRun > 0)
            {
                segment += $" ({noRun} with no run)";
            }
        }

        segments.Add(segment);
    }

    static void AddRuleSegment(List<string> segments, string entity, List<DayReview> days)
    {
        var judged = days
            .SelectMany(day => day.Rules)
            .SelectMany(rule => rule.Actions)
            .Where(action => action.EntityId == entity && action.Followed is not null)
            .ToList();

        if (judged.Count == 0)
        {
            return;
        }

        var followed = judged.Count(action => action.Followed == true);
        segments.Add($"{followed} of {judged.Count} rule actions followed");
    }

    static IEnumerable<string> NoteLines(List<DayReview> days)
    {
        return days
            .Where(day => day.AiNote is not null)
            .OrderByDescending(day => day.Day)
            .Take(NoteCount)
            .Select(day => $"- {day.Day:yyyy-MM-dd}: {OneLine(day.AiNote!)}");
    }

    // A note is the AI's text, written from facts the user's words reach. Kept on one line, it cannot start a heading or
    // a rule of its own in the drafting prompt.
    static string OneLine(string note)
    {
        return string.Join(' ', note.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries));
    }

    static string Times(int count)
    {
        return count == 1 ? "time" : "times";
    }
}
