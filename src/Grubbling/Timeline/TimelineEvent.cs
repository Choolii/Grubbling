using Grubbling.Executor;

namespace Grubbling.Timeline;

// One line of the Timeline. It is built on read from the action log, the goal checks, the rule runs and the daily reviews,
// so nothing here is stored twice.
public sealed record TimelineEvent
{
    public DateTimeOffset TimeUtc { get; init; }

    // One of TimelineTypes.
    public string Type { get; init; } = string.Empty;

    // A short line, such as "Turn on Floor heating".
    public string Title { get; init; } = string.Empty;

    // One plain sentence about why it happened.
    public string Why { get; init; } = string.Empty;

    // The device it is about, when there is one. A rule names the first device of its actions.
    public string? EntityId { get; init; }

    public string? InstructionId { get; init; }

    // The facts behind the event, as label and value pairs (see LogDetail).
    public List<LogDetail> Details { get; init; } = [];

    // The running blocks of a decision, so the page can draw them on a price strip. Null for every other event.
    public List<LogBlock>? Blocks { get; init; }

    // One of TimelineTints.
    public string Tint { get; init; } = string.Empty;
}
