using Grubbling.Economy;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;

namespace Grubbling.DayPlans;

// Reads a quota's energy meter as kWh. The meter counts up, so the reading is a total, not one hour's use.
public static class QuotaMeter
{
    // The reading in kWh, or null when the meter is unknown, has no number now, or its unit is not an energy unit.
    public static decimal? KwhOf(EntityState? state)
    {
        if (state is null)
        {
            return null;
        }

        var factor = EnergyDayMaker.ToKwh(HomeOverview.ReadText(state, "unit_of_measurement"));
        var value = StateValues.NumberOf(state.State);
        return factor is { } scale && value is { } number ? number * scale : null;
    }
}
