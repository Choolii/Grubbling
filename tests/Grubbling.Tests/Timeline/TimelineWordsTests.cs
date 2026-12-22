using Grubbling.Timeline;
using Xunit;

namespace Grubbling.Tests.Timeline;

// The words the timeline uses for a call. A temperature call says what it set, when the log kept the temperature.
public sealed class TimelineWordsTests
{
    static readonly Dictionary<string, string?> Names = new() { ["climate.heat_pump"] = "Luftvärmepumpen" };

    [Fact]
    public void ASetTemperature_SaysWhatItSet()
    {
        var text = TimelineWords.ActionOf("climate.set_temperature", "climate.heat_pump", Names, "20 °C");

        Assert.Equal("set Luftvärmepumpen to 20 °C", text);
    }

    [Fact]
    public void ASetTemperature_WithoutTheTemperature_KeepsTheOldWords()
    {
        var text = TimelineWords.ActionOf("climate.set_temperature", "climate.heat_pump", Names);

        Assert.Equal("set temperature Luftvärmepumpen", text);
    }

    [Fact]
    public void ATurnOn_IgnoresAnyTemperature()
    {
        var text = TimelineWords.ActionOf("switch.turn_on", "switch.floor_heat", new Dictionary<string, string?> { ["switch.floor_heat"] = "Floor heating" }, "20 °C");

        Assert.Equal("turn on Floor heating", text);
    }
}
