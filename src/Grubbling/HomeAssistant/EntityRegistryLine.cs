namespace Grubbling.HomeAssistant;

// Where an entity is and which device it belongs to, from Home Assistant's registries. The states do not carry this.
// Null fields are the ones Home Assistant does not have, such as an entity with no device.
public sealed record EntityRegistryLine
{
    public string EntityId { get; init; } = string.Empty;

    public string? Area { get; init; }

    public string? DeviceId { get; init; }

    // The name the user gave the device in Home Assistant wins over the name the integration gave it.
    public string? DeviceName { get; init; }

    public string? Manufacturer { get; init; }

    public string? Model { get; init; }

    // The integration of the device, such as "tuya". Null for an entity with no device.
    public string? Integration { get; init; }
}
