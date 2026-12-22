namespace Grubbling.Reviews;

// Keeps reviews.json small. A day is kept in full until its whole week is older than FullDays. Then the week is folded
// into one summary, and the summary is dropped once it is older than SummaryDays. Pure: it changes only the data it is given.
public static class ReviewCompaction
{
    // Days younger than this are kept in full, so the last two weeks can be read day by day.
    public const int FullDays = 14;

    // Week summaries older than this are deleted. That is twelve weeks.
    public const int SummaryDays = 84;

    public static void Fold(ReviewData data, DateOnly today)
    {
        FoldOldWeeks(data, today);
        DropOldSummaries(data, today);
    }

    // A week is folded only when its last day, Sunday, is older than FullDays. Every other day of the week is older still,
    // so no day is folded while it is young. Weeks are checked oldest first.
    static void FoldOldWeeks(ReviewData data, DateOnly today)
    {
        var weekStarts = data.Days
            .Select(day => WeekStartOf(day.Day))
            .Distinct()
            .Order()
            .ToList();

        foreach (var weekStart in weekStarts)
        {
            var sunday = weekStart.AddDays(6);
            if (today.DayNumber - sunday.DayNumber <= FullDays)
            {
                continue;
            }

            var days = data.Days.Where(day => WeekStartOf(day.Day) == weekStart).ToList();
            data.Weeks.Add(WeekSummaryMaker.Make(weekStart, days));
            data.Days.RemoveAll(day => WeekStartOf(day.Day) == weekStart);
        }
    }

    static void DropOldSummaries(ReviewData data, DateOnly today)
    {
        data.Weeks.RemoveAll(week => today.DayNumber - week.WeekStart.DayNumber > SummaryDays);
    }

    // The Monday of the week the day is in. Weeks start on Monday, as the goal checks' weekdays do.
    public static DateOnly WeekStartOf(DateOnly day)
    {
        var sinceMonday = ((int)day.DayOfWeek + 6) % 7;
        return day.AddDays(-sinceMonday);
    }
}
