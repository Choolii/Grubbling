using System.Text.Json;

namespace Grubbling.Rules;

// One Home Assistant service call, such as switch.turn_off on a device. Notify actions name no entity.
public sealed class RuleAction
{
    // Written as domain.service, such as switch.turn_off.
    public string? Service { get; set; }

    public string? EntityId { get; set; }

    // Extra service data, such as the text of a notification. Null when the service needs nothing extra.
    public Dictionary<string, JsonElement>? Data { get; set; }
}
