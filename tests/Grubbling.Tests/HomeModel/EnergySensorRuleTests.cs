using Grubbling.HomeModel;
using Xunit;

namespace Grubbling.Tests.HomeModel;

// The energy sensor of a device must be a sensor. Blank means no sensor.
public sealed class EnergySensorRuleTests
{
    const string Refused = "The energy sensor must be a sensor, such as sensor.heat_pump_energy. Leave it out when there is none.";

    [Fact]
    public void EnergySensor_ThatIsNotASensor_IsRefused()
    {
        var profile = new DeviceProfile { EntityId = "climate.heat_pump", EnergySensorId = "switch.x" };

        Assert.Equal(Refused, DeviceProfileRules.FindProblem(profile));
    }

    [Fact]
    public void EnergySensor_ThatIsBlank_IsAllowed()
    {
        var profile = new DeviceProfile { EntityId = "climate.heat_pump", EnergySensorId = "   " };

        Assert.Null(DeviceProfileRules.FindProblem(profile));
    }

    [Fact]
    public void EnergySensor_ThatIsASensor_IsAllowed()
    {
        var profile = new DeviceProfile { EntityId = "climate.heat_pump", EnergySensorId = "sensor.heat_pump_energy" };

        Assert.Null(DeviceProfileRules.FindProblem(profile));
    }
}
