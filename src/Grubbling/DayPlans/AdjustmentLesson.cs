namespace Grubbling.DayPlans;

// One thing the AI learned about an adjustment from a daily review, such as "the bedroom is over 20.5 °C in the afternoon".
// Id is short, so the page can name it in a URL. LearnedOn is the day of the review it came from.
public sealed record AdjustmentLesson(string Id, string Text, DateOnly LearnedOn);

// The lessons of one adjustment, and the review day they were last written from. The same day is never learned twice.
public sealed class AdjustmentLessonBook
{
    public string InstructionId { get; set; } = string.Empty;

    public List<AdjustmentLesson> Lessons { get; set; } = [];

    public DateOnly LastDay { get; set; }
}
