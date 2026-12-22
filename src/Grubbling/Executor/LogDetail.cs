namespace Grubbling.Executor;

// One label and value under a log entry, such as ("Chosen", "01:30–03:30"). The text is plain, so a person and the AI read
// the same words. There is no schema per kind, so each kind writes the pairs it knows, and nothing else has to change.
public sealed record LogDetail(string Label, string Value);
