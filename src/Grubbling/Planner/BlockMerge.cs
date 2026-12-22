namespace Grubbling.Planner;

// Joins blocks that touch or overlap into one. The cheapest pieces and the planned blocks both merge this way, so the
// rule is written once. Pure.
public static class BlockMerge
{
    // The earliest block keeps its own fields, such as its reason. Only its end moves, and withEnd builds that copy.
    public static List<T> Merge<T>(
        IEnumerable<T> items,
        Func<T, DateTimeOffset> startOf,
        Func<T, DateTimeOffset> endOf,
        Func<T, DateTimeOffset, T> withEnd)
    {
        var merged = new List<T>();
        foreach (var item in items.OrderBy(startOf))
        {
            if (merged.Count == 0 || startOf(item) > endOf(merged[^1]))
            {
                merged.Add(item);
                continue;
            }

            var last = merged[^1];
            merged[^1] = withEnd(last, Times.Later(endOf(last), endOf(item)));
        }

        return merged;
    }
}
