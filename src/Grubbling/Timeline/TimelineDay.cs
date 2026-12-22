namespace Grubbling.Timeline;

// One local day of the timeline: the day's score line and the events in time order.
public sealed record TimelineDay(DateOnly Day, string? Score, List<TimelineEvent> Events);
