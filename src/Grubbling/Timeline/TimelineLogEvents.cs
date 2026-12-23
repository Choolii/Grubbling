using Grubbling.Executor;
using Grubbling.Planner;

namespace Grubbling.Timeline;

// The action log's entries as timeline events. A ran or dry run entry with no service is a rule firing, and the rule runs
// show those, so it is left out here rather than shown twice.
public static class TimelineLogEvents
{
    public static List<TimelineEvent> From(IEnumerable<LogEntry> entries, TimeZoneInfo zone, Dictionary<string, string?> names)
    {
        return entries
            .Select(entry => Of(entry, zone, names))
            .OfType<TimelineEvent>()
            .ToList();
    }

    static TimelineEvent? Of(LogEntry entry, TimeZoneInfo zone, Dictionary<string, string?> names)
    {
        switch (entry.Kind)
        {
            case LogKinds.Plan:
                return Decision(entry, zone, names);

            case LogKinds.DayPlan:
                return DayPlanned(entry);

            case LogKinds.DaysAhead:
                return Event(entry, TimelineTypes.Decision, "Looked at the coming days", entry.Message, TimelineTints.Info);

            case LogKinds.Ran:
            case LogKinds.DryRun:
                return Ran(entry, names);

            case LogKinds.Skipped:
            case LogKinds.Failed:
                return Problem(entry, names);

            case LogKinds.Override:
                return ByHand(entry, names);

            case LogKinds.Paused:
                return Event(entry, TimelineTypes.Manual, "Rule paused", entry.Message, TimelineTints.Neutral);

            case LogKinds.Resumed:
                return Event(entry, TimelineTypes.Manual, "Rule resumed", entry.Message, TimelineTints.Neutral);

            case LogKinds.AgentNote:
                return AgentNote(entry);

            case LogKinds.AgentNotify:
                return AgentNotify(entry);

            case LogKinds.McpChange:
                return Event(entry, TimelineTypes.Manual, $"{entry.AgentName} via MCP", entry.Message, TimelineTints.Neutral);

            case LogKinds.ChatChange:
                return Event(entry, TimelineTypes.Manual, "You, in the chat", entry.Message, TimelineTints.Neutral);

            case LogKinds.Learned:
                return Price(entry, names);

            case LogKinds.Warning:
                return Warning(entry, names);

            default:
                return null;
        }
    }

    // A ran or dry run entry with no service is a rule firing, which the rule runs show. An agent's dry run is the exception:
    // it is a notification that was not sent, and nothing else shows it.
    static TimelineEvent? Ran(LogEntry entry, Dictionary<string, string?> names)
    {
        if (entry.Service is not null)
        {
            return Action(entry, entry.Service, names);
        }

        if (entry.Kind == LogKinds.DryRun && entry.AgentName is not null)
        {
            return Event(entry, TimelineTypes.Info, $"{entry.AgentName} would notify: {entry.Title}", entry.Message, TimelineTints.Neutral);
        }

        return null;
    }

    // The plan's title names the device. Its line says how many runs it has and when the next one starts.
    static TimelineEvent Decision(LogEntry entry, TimeZoneInfo zone, Dictionary<string, string?> names)
    {
        var name = TimelineWords.NameOf(entry.EntityId, names) ?? "a goal";
        return Event(entry, TimelineTypes.Decision, $"Planned {name}", RunsText(entry.Blocks, zone), TimelineTints.Info);
    }

    // The outlook is the line. The planned steps show as blocks on the price strip, so the title only names the day.
    static TimelineEvent DayPlanned(LogEntry entry)
    {
        return Event(entry, TimelineTypes.Decision, "Planned the day", entry.Message, TimelineTints.Info);
    }

    static TimelineEvent Action(LogEntry entry, string service, Dictionary<string, string?> names)
    {
        var action = TimelineWords.ActionOf(service, entry.EntityId, names, SettingOf(entry));
        if (entry.Kind == LogKinds.DryRun)
        {
            return Event(entry, TimelineTypes.Action, $"Would {action}", entry.Message, TimelineTints.Neutral);
        }

        return Event(entry, TimelineTypes.Action, TimelineWords.Capitalize(action), entry.Message, TimelineTints.Good);
    }

    static TimelineEvent Problem(LogEntry entry, Dictionary<string, string?> names)
    {
        var word = entry.Kind == LogKinds.Failed ? "Failed" : "Skipped";
        var title = entry.Service is null
            ? word
            : $"{word}: {TimelineWords.ActionOf(entry.Service, entry.EntityId, names, SettingOf(entry))}";

        return Event(entry, TimelineTypes.Problem, title, entry.Message, TimelineTints.Bad);
    }

    // The temperature the log kept for the call, if any (see ActionDetails.SettingOf).
    static string? SettingOf(LogEntry entry)
    {
        return entry.Details?.FirstOrDefault(detail => detail.Label == ActionDetails.TemperatureLabel)?.Value;
    }

    static TimelineEvent ByHand(LogEntry entry, Dictionary<string, string?> names)
    {
        var name = TimelineWords.NameOf(entry.EntityId, names);
        var title = name is null ? "Changed by hand" : $"{name} changed by hand";
        return Event(entry, TimelineTypes.Manual, title, entry.Message, TimelineTints.Neutral);
    }

    // The agent's name is the title, and the note is the reason. A note names no device, so it has none on the timeline.
    static TimelineEvent AgentNote(LogEntry entry)
    {
        var title = entry.AgentName ?? "Agent";
        return Event(entry, TimelineTypes.Info, title, entry.Message, TimelineTints.Info);
    }

    // The notification's title says who sent it and what it says. The message is the reason, and the targets are in the details.
    // A request for approval already says "<agent> asks to act" as its title, so it is not called a notification.
    static TimelineEvent AgentNotify(LogEntry entry)
    {
        if (entry.RequestId is not null)
        {
            return Event(entry, TimelineTypes.Info, entry.Title ?? "An agent asks to act", entry.Message, TimelineTints.Info);
        }

        var agent = entry.AgentName ?? "Agent";
        return Event(entry, TimelineTypes.Info, $"{agent} sent a notification: {entry.Title}", entry.Message, TimelineTints.Info);
    }

    static TimelineEvent Price(LogEntry entry, Dictionary<string, string?> names)
    {
        var name = TimelineWords.NameOf(entry.EntityId, names);
        var title = name is null ? "Price sensor" : $"Price sensor: {name}";
        return Event(entry, TimelineTypes.Price, title, entry.Message, TimelineTints.Info);
    }

    static TimelineEvent Warning(LogEntry entry, Dictionary<string, string?> names)
    {
        var name = TimelineWords.NameOf(entry.EntityId, names);
        var title = name is null ? "Warning" : $"Warning: {name}";
        return Event(entry, TimelineTypes.Problem, title, entry.Message, TimelineTints.Bad);
    }

    static string RunsText(List<LogBlock>? blocks, TimeZoneInfo zone)
    {
        if (blocks is null or { Count: 0 })
        {
            return "No run in the plan.";
        }

        var next = blocks.Min(block => block.StartUtc);
        var runs = blocks.Count == 1 ? "1 run" : $"{blocks.Count} runs";
        return $"{runs}, next at {PlanText.DayAndTime(next, zone)}.";
    }

    // The details and the planned blocks the log kept come along unchanged.
    static TimelineEvent Event(LogEntry entry, string type, string title, string why, string tint)
    {
        return new TimelineEvent
        {
            TimeUtc = entry.TimeUtc,
            Type = type,
            Title = title,
            Why = why,
            EntityId = entry.EntityId,
            InstructionId = entry.InstructionId,
            Details = entry.Details ?? [],
            Blocks = entry.Blocks,
            Tint = tint
        };
    }
}
