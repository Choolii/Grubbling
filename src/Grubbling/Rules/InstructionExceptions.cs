namespace Grubbling.Rules;

// The failures the instruction workflow reports. Each one maps to one HTTP status in InstructionEndpoints.

// The AI answered twice and neither answer could be used. The message says why the last answer failed.
public sealed class DraftFailedException(string reason) : Exception(reason);

// The user asked for a change that the instruction's status does not allow. Answered with 409.
public sealed class InstructionStateException(string message) : Exception(message);

// The text the user sent is empty or too long. Answered with 400.
public sealed class InstructionInputException(string message) : Exception(message);

// No instruction has this id. Answered with 404.
public sealed class InstructionNotFoundException(string id) : Exception($"No instruction with id '{id}'.");

// The instruction changed, or was deleted, while a request was working on it. Answered with 409.
// This is a version check, not a lock: a lock would make Pause wait for a slow AI call.
public sealed class InstructionConflictException()
    : Exception("The instruction changed while you were working on it. Reload and try again.");
