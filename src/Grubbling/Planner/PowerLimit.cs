namespace Grubbling.Planner;

// Leaves out the time where the device would push the planned devices over the home's power limit. Pure.
public static class PowerLimit
{
    public static List<PriceSlot> FreeSlots(List<PriceSlot> slots, PlanPower? power)
    {
        if (power?.MaxKw is not { } maxKw)
        {
            return slots;
        }

        return slots
            .Where(slot => power.OthersKwAt(slot.StartUtc, slot.EndUtc) + power.DeviceKw <= maxKw)
            .ToList();
    }
}
