using System.Globalization;

namespace Grubbling.HomeAssistant;

// Home Assistant reports these words instead of a value while a device is offline or starting up.
// They are not changes a person made, and they are not numbers, so every check treats them the same way.
public static class StateValues
{
    public static bool IsPlaceholder(string? state)
    {
        return string.Equals(state, "unavailable", StringComparison.OrdinalIgnoreCase)
            || string.Equals(state, "unknown", StringComparison.OrdinalIgnoreCase);
    }

    // Home Assistant writes numbers with a dot, whatever the home's language. Null when the state is not a number,
    // such as "unavailable" or a mode like "heat".
    public static decimal? NumberOf(string? state)
    {
        return decimal.TryParse(state, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null;
    }
}
