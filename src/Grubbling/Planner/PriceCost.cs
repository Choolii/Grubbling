namespace Grubbling.Planner;

// What a stretch of time costs at the prices it overlaps: each price times the hours it applies to. Pure.
public static class PriceCost
{
    // Only the part of each slot inside the stretch counts. A stretch with no price costs nothing here, so the caller
    // checks that the stretch is priced when that matters.
    public static decimal Of(List<PriceSlot> slots, DateTimeOffset startUtc, DateTimeOffset endUtc)
    {
        decimal cost = 0;
        foreach (var slot in slots)
        {
            var overlap = Times.Overlap(slot.StartUtc, slot.EndUtc, startUtc, endUtc);
            // Ticks are exact. A double would drift a little, so equal-cost runs would not tie.
            cost += (decimal)overlap.Ticks / TimeSpan.TicksPerHour * slot.Price;
        }

        return cost;
    }
}
