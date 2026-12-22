using System.Net;
using Grubbling.HomeAssistant;
using Grubbling.Settings;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.HomeAssistant;

// The registry templates. A template may print only 262144 characters, so the devices are read once (one line each) and the
// entities one domain at a time (one line each, with area and device). Each line is a JSON array.
public sealed class EntityRegistryTests
{
    const string DeviceLines = """
        ["dev_floor","Floor heating","Acme","Heat 1","tuya"]
        ["dev_bare",null,null,null,null]
        """;

    const string SwitchLines = """
        ["switch.floor_heat","Bathroom","dev_floor"]
        ["switch.loose","Kitchen",null]
        """;

    [Fact]
    public async Task GetDeviceLinesAsync_PostsTheTemplate_AndParsesOneLinePerDevice()
    {
        var handler = new FakeHttpHandler(HttpStatusCode.OK, DeviceLines);
        var client = CreateClient(handler);

        var devices = await client.GetDeviceLinesAsync();

        Assert.Equal("POST", handler.Method);
        Assert.Equal("/api/template", handler.Path);
        Assert.Contains("device_attr", handler.Body);
        Assert.Contains("identifiers", handler.Body);
        Assert.Equal(2, devices.Count);
        Assert.Equal(new DeviceLine("dev_floor", "Floor heating", "Acme", "Heat 1", "tuya"), devices["dev_floor"]);
        Assert.Null(devices["dev_bare"].Name);
        Assert.Null(devices["dev_bare"].Integration);
    }

    [Fact]
    public async Task GetEntityPlacesAsync_ParsesEntitiesWithAndWithoutADevice()
    {
        var handler = new FakeHttpHandler(HttpStatusCode.OK, SwitchLines);
        var client = CreateClient(handler);

        var places = await client.GetEntityPlacesAsync("switch");

        Assert.Contains("states.switch", handler.Body);
        Assert.Equal(new EntityPlaceLine("switch.floor_heat", "Bathroom", "dev_floor"), places[0]);
        Assert.Equal(new EntityPlaceLine("switch.loose", "Kitchen", null), places[1]);
    }

    [Theory]
    [InlineData("switch; evil")]
    [InlineData("Switch")]
    [InlineData("")]
    [InlineData("a.b")]
    public async Task GetEntityPlacesAsync_Refuses_ADomainThatIsNotAPlainName(string domain)
    {
        var handler = new FakeHttpHandler(HttpStatusCode.OK, SwitchLines);
        var client = CreateClient(handler);

        await Assert.ThrowsAsync<ArgumentException>(() => client.GetEntityPlacesAsync(domain));

        Assert.Empty(handler.Calls);
    }

    [Fact]
    public async Task GetEntityRegistryAsync_JoinsTheDeviceToEachEntity_OneCallPerDomain()
    {
        var calls = new Queue<string>([DeviceLines, SwitchLines, """["light.kitchen","Kitchen",null]"""]);
        var scripted = new FakeHttpHandler(HttpStatusCode.OK, "") { Answer = _ => (HttpStatusCode.OK, calls.Dequeue()) };
        var client = CreateClient(scripted);

        var registry = await client.GetEntityRegistryAsync(["switch", "light", "switch", "bad domain"]);

        Assert.Equal(3, scripted.Calls.Count);
        var floor = registry["switch.floor_heat"];
        Assert.Equal("dev_floor", floor.DeviceId);
        Assert.Equal("Floor heating", floor.DeviceName);
        Assert.Equal("Acme", floor.Manufacturer);
        Assert.Equal("Heat 1", floor.Model);
        Assert.Equal("tuya", floor.Integration);
        Assert.Equal("Bathroom", floor.Area);
        Assert.Null(registry["light.kitchen"].DeviceId);
        Assert.Equal("Kitchen", registry["switch.loose"].Area);
    }

    [Fact]
    public async Task GetDeviceLinesAsync_ReturnsEmpty_ForEmptyBody()
    {
        var client = CreateClient(new FakeHttpHandler(HttpStatusCode.OK, string.Empty));

        Assert.Empty(await client.GetDeviceLinesAsync());
    }

    [Theory]
    [InlineData("not json", "not JSON")]
    [InlineData("""["only_id"]""", "wrong shape")]
    [InlineData("""[null,"Name","A","B","tuya"]""", "no id")]
    [InlineData("""["dev","Name","A","B"]""", "wrong shape")]
    public async Task GetDeviceLinesAsync_Throws_ForABadLine(string line, string expected)
    {
        var client = CreateClient(new FakeHttpHandler(HttpStatusCode.OK, line));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => client.GetDeviceLinesAsync());

        Assert.Contains(expected, error.Message);
    }

    [Theory]
    [InlineData("""{"entity_id":"a.b"}""", "not JSON")]
    [InlineData("""[null,"Kitchen",null]""", "no id")]
    public async Task GetEntityPlacesAsync_Throws_ForABadLine(string line, string expected)
    {
        var client = CreateClient(new FakeHttpHandler(HttpStatusCode.OK, line));

        var error = await Assert.ThrowsAnyAsync<Exception>(() => client.GetEntityPlacesAsync("sensor"));

        Assert.Contains(expected, error.Message);
    }

    static HomeAssistantClient CreateClient(FakeHttpHandler handler)
    {
        var settings = new GrubblingSettings
        {
            HomeAssistantUrl = "http://ha.test:8123",
            HomeAssistantToken = "test-token"
        };

        return new HomeAssistantClient(new HttpClient(handler), settings);
    }
}

