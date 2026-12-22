namespace Grubbling.Reviews;

// The history of the home, for the drafting prompt. The text is built by code from the stored reviews (see ReviewHistoryText).
public sealed class ReviewHistory(DayReviewStore store)
{
    public async Task<string> DescribeAsync(DateOnly today, CancellationToken ct = default)
    {
        var data = await store.LoadAsync(ct);
        return ReviewHistoryText.Build(data.Days, today);
    }
}
