namespace Grubbling.Switches;

// An automation that ran lately. AutomationId is the id in its config, which is how a Grubbling rule is recognised.
public sealed record AutomationRun(string EntityId, string AutomationId, string Name, DateTimeOffset SeenUtc);
