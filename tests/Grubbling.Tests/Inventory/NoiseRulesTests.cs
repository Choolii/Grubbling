using Grubbling.Inventory;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Inventory;

// The noise rule is one plain list. Each kind is checked on its own, and the devices a person names are kept.
public sealed class NoiseRulesTests
{
    [Theory]
    [InlineData("update")]
    [InlineData("button")]
    [InlineData("scene")]
    [InlineData("script")]
    [InlineData("automation")]
    [InlineData("zone")]
    [InlineData("person")]
    [InlineData("sun")]
    [InlineData("tts")]
    [InlineData("conversation")]
    [InlineData("event")]
    [InlineData("image")]
    [InlineData("camera")]
    [InlineData("input_text")]
    [InlineData("input_number")]
    [InlineData("input_select")]
    [InlineData("input_datetime")]
    [InlineData("number")]
    [InlineData("select")]
    [InlineData("text")]
    public void KindOf_CountsEveryNoisyDomain(string domain)
    {
        var kind = NoiseRules.KindOf(EntityStates.Create($"{domain}.test"));

        Assert.Equal(domain, kind);
    }

    [Theory]
    [InlineData("signal_strength", "signal strength")]
    [InlineData("battery", "battery")]
    [InlineData("timestamp", "timestamp")]
    [InlineData("date", "date")]
    [InlineData("duration", "duration")]
    [InlineData("voltage", "voltage")]
    [InlineData("current", "current")]
    [InlineData("frequency", "frequency")]
    [InlineData("power_factor", "power factor")]
    [InlineData("data_rate", "data rate")]
    public void KindOf_CountsEveryNoisySensorClass(string deviceClass, string kind)
    {
        var entity = EntityStates.Create("sensor.test", "5", ("device_class", deviceClass));

        Assert.Equal(kind, NoiseRules.KindOf(entity));
    }

    [Theory]
    [InlineData("connectivity")]
    [InlineData("update")]
    [InlineData("problem")]
    [InlineData("battery")]
    public void KindOf_CountsEveryNoisyBinarySensorClass(string deviceClass)
    {
        var entity = EntityStates.Create("binary_sensor.test", "off", ("device_class", deviceClass));

        Assert.Equal($"binary sensor {deviceClass}", NoiseRules.KindOf(entity));
    }

    [Theory]
    [InlineData("diagnostic")]
    [InlineData("config")]
    public void KindOf_CountsEntitiesMarkedDiagnosticOrConfig(string category)
    {
        var entity = EntityStates.Create("switch.test", "on", ("entity_category", category));

        Assert.Equal(category, NoiseRules.KindOf(entity));
    }

    [Theory]
    [InlineData("switch.floor_heat", "on")]
    [InlineData("light.kitchen", "off")]
    [InlineData("climate.heat_pump", "heat")]
    [InlineData("water_heater.main", "heat")]
    [InlineData("fan.hall", "on")]
    [InlineData("lock.garage", "locked")]
    public void KindOf_KeepsTheDevicesAPersonNames(string entityId, string state)
    {
        Assert.Null(NoiseRules.KindOf(EntityStates.Create(entityId, state)));
    }

    // Power and energy are kept on purpose: the planner and the use line need them.
    [Fact]
    public void KindOf_KeepsPowerAndTemperatureSensors()
    {
        Assert.Null(NoiseRules.KindOf(EntityStates.Create("sensor.floor_power", "1800", ("device_class", "power"))));
        Assert.Null(NoiseRules.KindOf(EntityStates.Create("sensor.outdoor", "3.2", ("device_class", "temperature"))));
        Assert.Null(NoiseRules.KindOf(EntityStates.Create("binary_sensor.door", "off", ("device_class", "door"))));
    }
}
