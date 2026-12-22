using Grubbling.HomeAssistant;
using Grubbling.Planner;

namespace Grubbling.Switches;

// Whether a device is on or off. It is read the same way the planner reads a device (see OnTime), so "heat" and "eco" are on,
// and "off" and "idle" are off. Pure.
public static class SwitchReading
{
    public const string On = "on";
    public const string Off = "off";

    // Null for unavailable and unknown, because a device coming back is not a switch.
    public static string? Of(EntityState? state)
    {
        if (state is null || StateValues.IsPlaceholder(state.State))
        {
            return null;
        }

        return OnTime.IsRunning(state.State) ? On : Off;
    }
}
