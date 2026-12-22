using System.Globalization;
using System.Text.Json;
using Grubbling.Checks;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;

namespace Grubbling.Expectations;

// What a device should show after Grubbling called a service on it, such as a mode of "heat" after set_hvac_mode, or a
// setting of 22 after set_temperature. Code checks it a little later, with no AI. Mode is the state text, Setting the
// number SettingReadings reads; one of the two is set.
public sealed record ExpectedState(string EntityId, string? Mode, decimal? Setting)
{
    // Null when the call has no state to check, such as a notification. Pure.
    public static ExpectedState? Of(string service, string? entityId, Dictionary<string, JsonElement>? data)
    {
        if (string.IsNullOrWhiteSpace(entityId))
        {
            return null;
        }

        var onOff = RuleFollowThrough.ExpectedStateOf(service, entityId);
        if (onOff is not null)
        {
            return new ExpectedState(entityId, onOff, null);
        }

        return service switch
        {
            "climate.set_hvac_mode" => ModeOf(entityId, data, "hvac_mode"),
            "climate.set_temperature" or "water_heater.set_temperature" => SettingOf(entityId, data, "temperature"),
            "number.set_value" or "input_number.set_value" => SettingOf(entityId, data, "value"),
            _ => null
        };
    }

    // True when the device shows what was expected, false when it does not, null when its state is not known.
    public bool? IsMetBy(EntityState? state)
    {
        if (state is null)
        {
            return null;
        }

        if (Mode is not null)
        {
            return string.Equals(state.State, Mode, StringComparison.OrdinalIgnoreCase);
        }

        return SettingReadings.SettingOf(state) == Setting;
    }

    // What the device should show, for the log, such as "heat" or "22".
    public string Words => Mode ?? Setting!.Value.ToString(CultureInfo.InvariantCulture);

    // What the device shows now, in the same words.
    public string ShownBy(EntityState? state)
    {
        if (state is null)
        {
            return "unknown";
        }

        if (Mode is not null)
        {
            return state.State;
        }

        return SettingReadings.SettingOf(state)?.ToString(CultureInfo.InvariantCulture) ?? state.State;
    }

    static ExpectedState? ModeOf(string entityId, Dictionary<string, JsonElement>? data, string key)
    {
        if (data is null || !data.TryGetValue(key, out var value) || value.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        return new ExpectedState(entityId, value.GetString(), null);
    }

    static ExpectedState? SettingOf(string entityId, Dictionary<string, JsonElement>? data, string key)
    {
        if (data is null || !data.TryGetValue(key, out var value) || value.ValueKind != JsonValueKind.Number)
        {
            return null;
        }

        return new ExpectedState(entityId, null, value.GetDecimal());
    }
}
