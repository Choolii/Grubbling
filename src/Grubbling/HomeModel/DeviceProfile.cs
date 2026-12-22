namespace Grubbling.HomeModel;

// What the user taught Grubbling about one device. Home Assistant does not know any of this.
public sealed class DeviceProfile
{
    public string EntityId { get; set; } = string.Empty;

    // Other names the user calls the device by, such as "the car" or "water heater".
    public List<string> Nicknames { get; set; } = [];

    // Wins over the area Home Assistant has for the device, because the user knows better.
    public string? Room { get; set; }

    // True when the load can be moved in time, such as a water heater.
    public bool CanShift { get; set; }

    // Typical draw while running. The user states it; Grubbling does not measure it.
    public decimal? PowerKw { get; set; }

    // A sensor that counts the device's energy in kWh, such as a heat pump's own meter or a smart plug. Grubbling reads it
    // once a day to show on the Economy tab what the device's energy cost, and how well its use was timed.
    public string? EnergySensorId { get; set; }

    // Null means "use the default for this domain". Locks and alarms default to protected.
    // The user may un-protect a device explicitly. The executor (M3) must enforce protection too, not only the UI.
    public bool? IsProtected { get; set; }

    // True when agents may switch this device without asking the user first, for the agents that were given a right to it
    // (see AgentActionRight). A protected device can never have it (see DeviceProfileRules).
    public bool AgentsMayAct { get; set; }

    public string? Notes { get; set; }
}
