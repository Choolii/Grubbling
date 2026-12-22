namespace Grubbling.Planner;

// Tells whether the prices leave no gap in a window. A gap usually means tomorrow's prices are not out yet, so the
// planner waits or uses a fallback instead of trusting a cheapest-time pick.
public static class PriceCoverage
{
    public static bool Covers(List<PriceSlot> slots, DateTimeOffset fromUtc, DateTimeOffset toUtc)
    {
        // An empty window has nothing to cover.
        if (toUtc <= fromUtc)
        {
            return true;
        }

        // covered is the first moment not yet known to have a price. Slots are walked in start order.
        var covered = fromUtc;
        foreach (var slot in slots.OrderBy(item => item.StartUtc))
        {
            if (slot.StartUtc > covered)
            {
                return false;
            }

            covered = Times.Later(covered, slot.EndUtc);
            if (covered >= toUtc)
            {
                return true;
            }
        }

        return false;
    }
}
