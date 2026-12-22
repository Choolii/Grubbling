namespace Grubbling.Reviews;

// The AI's note on a day, after its answer passed the checks in ReviewNoteReader.
public sealed record DailyNote(string Note, List<ReviewSuggestion> Suggestions);
