using Grubbling.HomeModel;

namespace Grubbling.Tests.Fakes;

// A small home for the validator tests. Each device is here for a reason: a shiftable heater, a protected lock,
// a device with no profile, a device whose service is not allowed, and so on.
public static class TestHome
{
    public static HomeSnapshot Create()
    {
        return new HomeSnapshot
        {
            Rooms =
            [
                new HomeRoom
                {
                    Name = "Bathroom",
                    Devices =
                    [
                        Device("switch.water_heater", new DeviceProfile { CanShift = true, PowerKw = 2m }),
                        Device("switch.floor_heat"),
                        Device("climate.heat_pump"),
                        Device("water_heater.main"),
                        Device("binary_sensor.balcony_door")
                    ]
                }
            ],
            Unassigned =
            [
                Device("lock.garage", isProtected: true),
                Device("light.kitchen"),
                Device("fan.hall"),
                Device("cover.garage_door"),
                Device("vacuum.kitchen"),
                Device("switch.boiler", new DeviceProfile { CanShift = true }),
                Device("switch.safe_socket", isProtected: true)
            ]
        };
    }

    public static HomeDevice Device(string entityId, DeviceProfile? profile = null, bool isProtected = false)
    {
        var domain = entityId[..entityId.IndexOf('.')];

        return new HomeDevice
        {
            EntityId = entityId,
            Name = entityId,
            Domain = domain,
            State = "off",
            Profile = profile,
            IsProtected = isProtected
        };
    }
}
