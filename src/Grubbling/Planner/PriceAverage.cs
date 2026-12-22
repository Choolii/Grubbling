namespace Grubbling.Planner;

// The average price over some blocks of time. Each price counts for as long as it lasts, so a 15-minute price
// weighs a quarter of an hour's price. Pure.
public static class PriceAverage
{
    // The callers only ask for blocks the prices cover, so there is always something to average.
    public static decimal Of(List<PriceSlot> slots, List<TimeBlock> blocks)
    {
        var weighted = 0m;
        var minutes = 0m;

        foreach (var block in blocks)
        {
            foreach (var slot in slots)
            {
                var overlap = (decimal)Times.Overlap(slot.StartUtc, slot.EndUtc, block.StartUtc, block.EndUtc).TotalMinutes;
                weighted += slot.Price * overlap;
                minutes += overlap;
            }
        }

        return minutes == 0 ? 0 : weighted / minutes;
    }
}
