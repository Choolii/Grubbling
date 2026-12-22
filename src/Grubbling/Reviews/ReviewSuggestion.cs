namespace Grubbling.Reviews;

// A change the AI suggests the user could make. InstructionId names the instruction it is for, or is null for a new one.
public sealed record ReviewSuggestion(string Text, string? InstructionId);
