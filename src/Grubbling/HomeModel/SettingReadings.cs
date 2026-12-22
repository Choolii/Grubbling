using Grubbling.HomeAssistant;

namespace Grubbling.HomeModel;

// Reads a device's temperature setting and the range it allows. A number entity's state is its setting, with its range
// in "min" and "max". A climate or water heater keeps all three in attributes. Pure.
public static class SettingReadings
{
    public static decimal? SettingOf(EntityState state)
    {
        if (state.Domain == "number")
        {
            return StateValues.NumberOf(state.State);
        }

        return HomeOverview.ReadNumber(state, "temperature");
    }

    public static decimal? LowestOf(EntityState state)
    {
        return HomeOverview.ReadNumber(state, state.Domain == "number" ? "min" : "min_temp");
    }

    public static decimal? HighestOf(EntityState state)
    {
        return HomeOverview.ReadNumber(state, state.Domain == "number" ? "max" : "max_temp");
    }
}
