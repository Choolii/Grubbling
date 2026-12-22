namespace Grubbling.Agents;

// The services an agent may call, by domain. This is the one list: the save checks, the call tool and the agent page all read it.
// A service that is not here is refused, and so is a domain that is not here. Notify has its own tool, so it is not listed.
public static class AgentActionTable
{
    public static readonly IReadOnlyDictionary<string, string[]> Services = new Dictionary<string, string[]>
    {
        ["switch"] = ["turn_on", "turn_off"],
        ["light"] = ["turn_on", "turn_off"],
        ["fan"] = ["turn_on", "turn_off"],
        ["input_boolean"] = ["turn_on", "turn_off"],
        ["climate"] = ["set_temperature", "set_hvac_mode", "turn_off"],
        ["water_heater"] = ["set_temperature", "turn_off"],
        ["cover"] = ["open_cover", "close_cover"]
    };

    public static bool Allows(string domain, string service)
    {
        return Services.TryGetValue(domain, out var names) && names.Contains(service);
    }

    // "climate.set_temperature" becomes "climate". A name without a dot has no domain, so nothing matches it.
    public static string DomainOf(string name)
    {
        return name.Split('.')[0];
    }

    // "climate.set_temperature" becomes "set_temperature". A name without a dot is returned as it is.
    public static string ServiceOf(string name)
    {
        var parts = name.Split('.');
        return parts.Length == 2 ? parts[1] : name;
    }
}
