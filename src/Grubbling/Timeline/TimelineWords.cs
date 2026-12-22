namespace Grubbling.Timeline;

// The words the timeline uses for devices and services. The name comes from Home Assistant when it knows the device.
public static class TimelineWords
{
    // "Floor heating", or the entity id when no name is known. Null when the event names no device.
    public static string? NameOf(string? entityId, Dictionary<string, string?> names)
    {
        if (string.IsNullOrWhiteSpace(entityId))
        {
            return null;
        }

        return names.GetValueOrDefault(entityId) ?? entityId;
    }

    // "turn on Floor heating" for switch.turn_on. A call that names no device keeps its service, such as "notify.phone".
    // A temperature call names the temperature it sets, such as "set Heat pump to 20 °C", when the log kept it.
    public static string ActionOf(string service, string? entityId, Dictionary<string, string?> names, string? setting = null)
    {
        var name = NameOf(entityId, names);
        if (name is null)
        {
            return service;
        }

        if (setting is not null && service.EndsWith(".set_temperature", StringComparison.Ordinal))
        {
            return $"set {name} to {setting}";
        }

        var verb = service.Split('.').Last().Replace('_', ' ');
        return $"{verb} {name}";
    }

    public static string Capitalize(string text)
    {
        if (text.Length == 0)
        {
            return text;
        }

        return char.ToUpperInvariant(text[0]) + text[1..];
    }
}
