using Grubbling.HomeAssistant;
using Grubbling.HomeModel;

namespace Grubbling.Inventory;

// The entities a person does not need to be asked about: updates, buttons, diagnostics and the like. They are counted,
// not kept, so the page and the AI see only the home's devices. Pure.
public static class NoiseRules
{
    // Domains that are never a device the user would name. Add a domain here and its entities are counted as noise.
    static readonly string[] NoisyDomains =
    [
        "update", "button", "scene", "script", "automation", "zone", "person", "sun", "tts", "conversation", "event",
        "image", "camera", "input_text", "input_number", "input_select", "input_datetime", "number", "select", "text"
    ];

    // Sensors that describe the network, the battery or the clock. Power and energy are kept on purpose.
    static readonly string[] NoisySensorClasses =
    [
        "signal_strength", "battery", "timestamp", "date", "duration", "voltage", "current",
        "frequency", "power_factor", "data_rate"
    ];

    static readonly string[] NoisyBinarySensorClasses = ["connectivity", "update", "problem", "battery"];

    // Entities Home Assistant marks as diagnostic or config. The user does not need them to understand the home.
    static readonly string[] NoisyCategories = ["diagnostic", "config"];

    // True for a domain whose entities are all noise, so the collector does not even ask Home Assistant about them.
    public static bool IsNoisyDomain(string domain)
    {
        return NoisyDomains.Contains(domain);
    }

    // The kind an entity is counted under, such as "update" or "signal strength". Null when the entity is kept.
    public static string? KindOf(EntityState entity)
    {
        if (IsNoisyDomain(entity.Domain))
        {
            return entity.Domain;
        }

        var deviceClass = HomeOverview.ReadText(entity, "device_class");
        if (entity.Domain == "sensor" && deviceClass is not null && NoisySensorClasses.Contains(deviceClass))
        {
            return KindName(deviceClass);
        }

        // Binary sensors share some names with domains, such as update, so they are counted with their own prefix.
        if (entity.Domain == "binary_sensor" && deviceClass is not null && NoisyBinarySensorClasses.Contains(deviceClass))
        {
            return $"binary sensor {KindName(deviceClass)}";
        }

        var category = HomeOverview.ReadText(entity, "entity_category");
        if (category is not null && NoisyCategories.Contains(category))
        {
            return category;
        }

        return null;
    }

    // "signal_strength" is shown as "signal strength".
    static string KindName(string deviceClass)
    {
        return deviceClass.Replace('_', ' ');
    }
}

