namespace Grubbling.Planner;

// One deadline and the time before it in which the device may run. The run must be done by DeadlineUtc and should not
// start before StartUtc. StartUtc can be in the past, and then the window is already in progress.
public sealed record GoalWindow(DateTimeOffset DeadlineUtc, DateTimeOffset StartUtc);
