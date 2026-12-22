namespace Grubbling.Agents;

// One tool call of a run: the tool, its arguments, the answer it got, and how long the tool took. Arguments and answer are cut
// when they are stored, so a long answer does not fill the run log.
public sealed record AgentStep(string Tool, string Arguments, string Answer, long DurationMs);
