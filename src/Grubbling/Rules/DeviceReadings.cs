using Grubbling.HomeAssistant;
using Grubbling.HomeModel;

namespace Grubbling.Rules;

// The number an adjustment reads from a device. A climate or water heater keeps its temperature in current_temperature,
// because its state is a mode such as "heat". Any other device reads its state. Pure.
public static class DeviceReadings
{
    // Devices whose state is a mode, such as "heat", with their own temperature in an attribute. A number is not one:
    // its state is its value.
    static readonly HashSet<string> OwnTemperatureDomains = ["climate", "water_heater"];

    // True for a device that reports its own temperature, such as a climate or a water heater.
    public static bool KeepsOwnTemperature(string domain)
    {
        return OwnTemperatureDomains.Contains(domain);
    }

    public static decimal? NumberOf(EntityState state)
    {
        if (KeepsOwnTemperature(state.Domain))
        {
            return HomeOverview.ReadNumber(state, "current_temperature");
        }

        return StateValues.NumberOf(state.State);
    }
}
