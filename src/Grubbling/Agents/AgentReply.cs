namespace Grubbling.Agents;

// What the model wrote in one of its turns, and how many tool calls the run had made before it, so the run page can show
// the words between the steps they came between. Cut when it is stored.
public sealed record AgentReply(string Text, int AfterSteps);
