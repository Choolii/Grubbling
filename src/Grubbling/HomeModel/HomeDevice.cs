namespace Grubbling.HomeModel;

// One device as the UI and the AI see it: Home Assistant facts plus what the user taught.
public sealed record HomeDevice
{
    public string EntityId { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public string Domain { get; init; } = string.Empty;

    public string State { get; init; } = string.Empty;

    public string? Unit { get; init; }

    public string? Room { get; init; }

    public DeviceProfile? Profile { get; init; }

    public bool IsProtected { get; init; }

    // Climate and water heater settings, read from the attributes. Null when the device does not report them.
    public decimal? TargetTemperature { get; init; }

    public decimal? CurrentTemperature { get; init; }

    public decimal? MinTemperature { get; init; }

    public decimal? MaxTemperature { get; init; }

    // The Home Assistant device class, such as temperature. A guard sensor must be of that class.
    public string? DeviceClass { get; init; }

    // When Home Assistant last heard from the device, so a sensor with a flat battery can be told from one that reports.
    // Default when it is not known.
    public DateTimeOffset LastSeenUtc { get; init; }
}
