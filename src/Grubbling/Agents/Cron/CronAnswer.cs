namespace Grubbling.Agents;

// The AI's answer for a cron expression, checked and cut. Problem is the reason the expression is not usable, or null.
// The explanation is one short sentence in the language of the request.
public sealed record CronAnswer(string? Cron, string Explanation, string? Problem);

// The AI answered, but not with a JSON object, so nothing in it can be used. Answered with 502, with the reason.
public sealed class CronAnswerException(string message) : Exception(message);
