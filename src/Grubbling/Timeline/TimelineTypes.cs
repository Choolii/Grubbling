namespace Grubbling.Timeline;

// The kinds of timeline event. The page and the tests compare against these, so no caller uses a loose string.
public static class TimelineTypes
{
    // A plan made for a goal.
    public const string Decision = "decision";

    // A service call that ran, or would have run in dry run.
    public const string Action = "action";

    // A rule that fired, or that did not run when it should have.
    public const string Rule = "rule";

    // What one deadline of a goal really got, or how a lowering of an adjustment ended.
    public const string Check = "check";

    // A device the user changed by hand, or a rule that was paused.
    public const string Manual = "manual";

    // The price sensor was learned again.
    public const string Price = "price";

    // A skipped or failed action, or a warning.
    public const string Problem = "problem";

    // A watched device went on or off, and what turned it.
    public const string Device = "device";

    // The day's review.
    public const string Review = "review";

    // Something an agent says or did that is not a problem: a note it wrote, or a run that finished.
    public const string Info = "info";
}

// The colour of an event. Set by the builder, so the page never guesses whether a line is good or bad.
public static class TimelineTints
{
    public const string Good = "good";
    public const string Bad = "bad";
    public const string Neutral = "neutral";
    public const string Info = "info";
}
