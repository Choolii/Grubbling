namespace Grubbling.Planner;

// A short text that changes when any price or the time it applies to changes. Between two passes the planner compares
// it, so a new day's prices, or a corrected price, makes the goals be planned again. It is only compared inside one
// run of the app, so the hash does not have to be the same after a restart. Null prices mean no price sensor is set.
public static class PriceFingerprint
{
    public static string Of(PriceList? prices)
    {
        if (prices is null)
        {
            return "no-sensor";
        }

        var hash = new HashCode();
        foreach (var slot in prices.Slots)
        {
            hash.Add(slot.StartUtc);
            hash.Add(slot.Price);
        }

        return $"{prices.Slots.Count}|{hash.ToHashCode()}";
    }
}
