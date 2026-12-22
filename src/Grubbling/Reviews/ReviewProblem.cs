namespace Grubbling.Reviews;

// A warning or failure line of the log, and how many times it came. The page shows the count after the text, such as ×3.
public sealed record ReviewProblem(string Text, int Count);
