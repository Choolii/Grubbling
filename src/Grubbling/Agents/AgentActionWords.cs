using System.Text.Json;

namespace Grubbling.Agents;

// The words an action is shown in: what the call does, in plain words such as "set temperature to 21 °C". Pure, so the
// notification and the Home page say the same thing.
public static class AgentActionWords
{
    // "Pixel: clear the history older than 7 days". The device's name comes first, as in DeviceSubject.
    public static string PurgeSubject(string deviceName, int keepDays)
    {
        return $"{deviceName}: clear the history older than {keepDays} days";
    }

    // "Pixel: turn on", or "Floor heat: set temperature to 21 °C". The device's name comes first.
    public static string DeviceSubject(string deviceName, string service, Dictionary<string, JsonElement>? data)
    {
        return $"{deviceName}: {ServiceWords(service, data)}";
    }

    // "Instruction "Floor heat": pause". The instruction's text is kept as the user wrote it.
    public static string InstructionSubject(string text, string service)
    {
        return $"Instruction \"{text}\": {InstructionVerb(service)}";
    }

    // "pause" or "resume", for the two instruction services.
    public static string InstructionVerb(string service)
    {
        return service == AgentActionServices.PauseInstruction ? "pause" : "resume";
    }

    // "turn on", "set temperature to 21 °C", "set mode to heat" or "turn on at 50 %". Only the data that the service uses is said.
    public static string ServiceWords(string service, Dictionary<string, JsonElement>? data)
    {
        var name = AgentActionTable.ServiceOf(service);
        var words = Verb(name);
        if (data is null)
        {
            return words;
        }

        if (name == "set_temperature" && data.TryGetValue("temperature", out var temperature))
        {
            return $"{words} to {TextOf(temperature)} °C";
        }

        if (name == "set_hvac_mode" && data.TryGetValue("hvac_mode", out var mode))
        {
            return $"{words} to {TextOf(mode)}";
        }

        if (name == "turn_on" && data.TryGetValue("brightness_pct", out var brightness))
        {
            return $"{words} at {TextOf(brightness)} %";
        }

        return words;
    }

    static string Verb(string name)
    {
        return name switch
        {
            "turn_on" => "turn on",
            "turn_off" => "turn off",
            "open_cover" => "open",
            "close_cover" => "close",
            "set_temperature" => "set temperature",
            "set_hvac_mode" => "set mode",
            "disable_entity" => "disable",
            _ => name.Replace('_', ' ')
        };
    }

    // A word is shown as it is, and a number as it was written.
    static string TextOf(JsonElement value)
    {
        return value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : value.GetRawText();
    }
}
