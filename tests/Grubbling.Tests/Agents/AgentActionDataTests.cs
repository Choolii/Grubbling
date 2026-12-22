using System.Text.Json;
using Grubbling.Agents;
using Xunit;

namespace Grubbling.Tests.Agents;

// The data an agent may send with a service, and the table of services. Only what the table names is let through.
public sealed class AgentActionDataTests
{
    [Theory]
    [InlineData("light", "brightness_pct", "1", null)]
    [InlineData("light", "brightness_pct", "100", null)]
    [InlineData("light", "brightness_pct", "0", "brightness_pct must be a number from 1 to 100.")]
    [InlineData("light", "brightness_pct", "101", "brightness_pct must be a number from 1 to 100.")]
    [InlineData("light", "brightness_pct", "\"50\"", "brightness_pct must be a number from 1 to 100.")]
    [InlineData("climate", "temperature", "5", null)]
    [InlineData("climate", "temperature", "30", null)]
    [InlineData("climate", "temperature", "31", "temperature must be a number from 5 to 30.")]
    [InlineData("water_heater", "temperature", "30", null)]
    [InlineData("water_heater", "temperature", "75", null)]
    [InlineData("water_heater", "temperature", "80", "temperature must be a number from 30 to 75.")]
    public void ANumberMustBeInItsRange(string domain, string key, string value, string? expected)
    {
        var data = Parse($"{{\"{key}\": {value}}}");

        Assert.Equal(expected, AgentActionData.FindProblem(domain, data));
    }

    [Theory]
    [InlineData("heat", null)]
    [InlineData("fan_only", null)]
    [InlineData("heat_cool", null)]
    [InlineData("turbo", "hvac_mode must be one of: off, heat, cool, auto, heat_cool, dry, fan_only.")]
    public void AHvacModeMustBeOneOfTheWords(string mode, string? expected)
    {
        var data = Parse($"{{\"hvac_mode\": \"{mode}\"}}");

        Assert.Equal(expected, AgentActionData.FindProblem("climate", data));
    }

    [Fact]
    public void AKeyThatTheDomainDoesNotAllow_IsRefused()
    {
        Assert.Equal("'brightness' is not allowed for switch.", AgentActionData.FindProblem("switch", Parse("{\"brightness\": 50}")));
    }

    // A target key would pick another device when Home Assistant merges the data, so it is refused like any other key.
    [Fact]
    public void ATargetKey_IsRefused()
    {
        Assert.Equal("'entity_id' is not allowed for light.", AgentActionData.FindProblem("light", Parse("{\"entity_id\": \"light.hall\"}")));
    }

    [Fact]
    public void DataThatIsNotAnObject_IsRefused()
    {
        Assert.Equal("data must be an object, such as {\"temperature\": 21}.", AgentActionData.FindProblem("climate", Parse("[21]")));
    }

    [Fact]
    public void NoData_IsFine()
    {
        Assert.Null(AgentActionData.FindProblem("climate", null));
        Assert.Null(AgentActionData.FindProblem("switch", null));
    }

    [Theory]
    [InlineData("switch", "turn_on", true)]
    [InlineData("switch", "turn_off", true)]
    [InlineData("climate", "set_hvac_mode", true)]
    [InlineData("climate", "turn_on", false)]
    [InlineData("water_heater", "set_hvac_mode", false)]
    [InlineData("cover", "open_cover", true)]
    [InlineData("cover", "turn_on", false)]
    [InlineData("notify", "mobile_app_pixel", false)]
    public void TheTableNamesOnlyTheServicesItAllows(string domain, string service, bool allowed)
    {
        Assert.Equal(allowed, AgentActionTable.Allows(domain, service));
    }

    static JsonElement? Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}
