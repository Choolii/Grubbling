namespace Grubbling.Attention;

// What the Home page asks the user to look at: the problems of the last day that the user has not marked as seen, and
// the questions that wait for an answer. The agents' suggestions and requests have a card of their own.
public sealed record AttentionView(List<AttentionProblem> Problems, List<AttentionQuestion> Questions);

// A warning or failure from the log, such as a device that did not do what was expected.
public sealed record AttentionProblem(DateTimeOffset TimeUtc, string Kind, string Message, string? InstructionId, string? EntityId);

// Something that waits for the user's answer. Kind is "instruction" or "agent". Link is the page that answers it.
public sealed record AttentionQuestion(string Kind, string Title, string Text, string Link);
