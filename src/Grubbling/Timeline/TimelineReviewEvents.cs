using Grubbling.Executor;
using Grubbling.Reviews;

namespace Grubbling.Timeline;

// The day's review, placed at the time it was made. A review made on a later day belongs to the day it reviews, so it is
// shown at 23:59 of that day, and reads as the end of it.
public static class TimelineReviewEvents
{
    public static TimelineEvent Of(DayReview review, TimeZoneInfo zone)
    {
        var madeOn = ReviewClock.LocalDay(review.CreatedUtc, zone);
        var timeUtc = madeOn > review.Day ? EndOfDay(review.Day, zone) : review.CreatedUtc;

        return new TimelineEvent
        {
            TimeUtc = timeUtc,
            Type = TimelineTypes.Review,
            Title = "Day review",
            Why = review.Score,
            Details = DetailsOf(review),
            Tint = TimelineTints.Info
        };
    }

    static List<LogDetail> DetailsOf(DayReview review)
    {
        var details = new List<LogDetail>();
        if (review.AiNote is not null)
        {
            details.Add(new LogDetail("Note", review.AiNote));
        }

        details.AddRange(review.AiSuggestions.Select(suggestion => new LogDetail("Suggestion", suggestion.Text)));
        return details;
    }

    static DateTimeOffset EndOfDay(DateOnly day, TimeZoneInfo zone)
    {
        var local = new DateTime(day.Year, day.Month, day.Day, 23, 59, 0, DateTimeKind.Unspecified);
        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, zone));
    }
}
