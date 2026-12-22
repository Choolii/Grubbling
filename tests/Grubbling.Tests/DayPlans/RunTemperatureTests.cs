using System.Text.Json;
using Grubbling.DayPlans;
using Grubbling.HomeAssistant;
using Xunit;

namespace Grubbling.Tests.DayPlans;

// A sauna cabin with the heat pump's own reading, a Zigbee sensor, and one whose battery is flat.
public sealed class RunTemperatureTests
{
    static readonly DateTimeOffset Now = new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void TheCabin_IsTheAverageOfItsSensors_WithTheHeatPumpsOwnReading()
    {
        var reading = RunTemperature.Read([HeatPump("23.6"), Sensor("15.4", minutesAgo: 10)], Now);

        Assert.Equal(19.5m, reading!.Value);
        Assert.Equal("The average of 2 sensors is 19.5 °C, under 20 °C.", RunTemperature.FloorProblem(reading, 20m));
        Assert.Null(RunTemperature.CeilingProblem(reading, 22m));
    }

    // One warm sensor by the heater no longer ends a run on its own.
    [Fact]
    public void OneWarmSensor_DoesNotDecideAlone()
    {
        var reading = RunTemperature.Read([HeatPump("23.6"), Sensor("16.0", minutesAgo: 10)], Now);

        Assert.Null(RunTemperature.CeilingProblem(reading, 22m));
    }

    [Fact]
    public void ASensorThatHasNotReported_ForHours_IsLeftOut()
    {
        var reading = RunTemperature.Read([Sensor("15.0", minutesAgo: 7 * 60), Sensor("17.2", minutesAgo: 5)], Now);

        Assert.Equal(17.2m, reading!.Value);
        Assert.Equal("Bastu sensor is 17.2 °C, over 17 °C.", RunTemperature.CeilingProblem(reading, 17m));
    }

    [Fact]
    public void AnUnavailableSensor_IsLeftOut_AndNoReadingDecidesNothing()
    {
        var reading = RunTemperature.Read([Sensor("unavailable", minutesAgo: 5), null], Now);

        Assert.Null(reading);
        Assert.Null(RunTemperature.FloorProblem(reading, 16m));
    }

    static EntityState HeatPump(string current)
    {
        return new EntityState
        {
            EntityId = "climate.bastu_ac",
            State = "heat",
            Attributes = new() { ["current_temperature"] = JsonSerializer.SerializeToElement(decimal.Parse(current, System.Globalization.CultureInfo.InvariantCulture)) },
            LastUpdated = Now.AddMinutes(-1)
        };
    }

    static EntityState Sensor(string value, int minutesAgo)
    {
        return new EntityState
        {
            EntityId = "sensor.bastu",
            State = value,
            Attributes = new() { ["friendly_name"] = JsonSerializer.SerializeToElement("Bastu sensor") },
            LastUpdated = Now.AddMinutes(-minutesAgo)
        };
    }
}
