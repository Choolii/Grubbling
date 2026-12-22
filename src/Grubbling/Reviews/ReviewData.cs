namespace Grubbling.Reviews;

// The whole content of reviews.json: the days kept in full, and the weeks folded into summaries.
public sealed class ReviewData
{
    public List<DayReview> Days { get; set; } = [];

    public List<WeekSummary> Weeks { get; set; } = [];
}
