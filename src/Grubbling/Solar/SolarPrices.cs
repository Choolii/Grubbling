using Grubbling.Planner;

namespace Grubbling.Solar;

// The price of running one device when the sun covers some of it. The part the sun covers costs what the electricity would
// have been sold for, and the rest costs the normal price. Pure.
public static class SolarPrices
{
    public static List<PriceSlot> Of(List<PriceSlot> slots, PlanPower? power)
    {
        if (power?.Solar is not { } solar)
        {
            return slots;
        }

        var byHour = solar.Hours.ToDictionary(hour => hour.StartUtc, hour => hour.Kwh);
        return slots.Select(slot => WithSun(slot, power, solar, byHour)).ToList();
    }

    // The home's own use and the other goals take their share of the sun first.
    static PriceSlot WithSun(PriceSlot slot, PlanPower power, SolarPlan solar, Dictionary<DateTimeOffset, decimal> byHour)
    {
        var start = slot.StartUtc.ToUniversalTime();
        var hour = start.AddTicks(-(start.Ticks % TimeSpan.TicksPerHour));
        var left = byHour.GetValueOrDefault(hour) - solar.HomeUseKw - power.OtherGoalsKwAt(slot.StartUtc, slot.EndUtc);
        if (left <= 0)
        {
            return slot;
        }

        var covered = Math.Min(1, left / power.DeviceKw);
        return slot with { Price = covered * solar.SellPrice + (1 - covered) * slot.Price };
    }
}
