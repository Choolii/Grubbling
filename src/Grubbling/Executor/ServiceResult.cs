namespace Grubbling.Executor;

// What the runner did with one call, and the line the log kept for it. An agent's answer shows that line, so the agent and
// the action log give the same reason.
public sealed record ServiceResult(ActionOutcome Outcome, string Why);
