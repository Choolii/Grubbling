using System.Net;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.HomeModel;

public sealed class DeviceLookupTests
{
    const string FloorHeatJson = """{"entity_id":"switch.floor_heat","state":"on","attributes":{"friendly_name":"Floor heating"}}""";

    [Fact]
    public async Task FindDevice_ReadsTheStateFromTheCache_WithoutAskingHomeAssistant()
    {
        using var folder = new TempDirectory();
        var cache = new StateCache();
        cache.Load(InstructionRig.HomeStateList());
        var (lookup, handler) = Create(folder, cache, new Dictionary<string, FakeRoute>());

        var device = await lookup.FindDeviceAsync("switch.floor_heat");

        Assert.Equal("switch.floor_heat", device!.EntityId);
        Assert.DoesNotContain(handler.Calls, call => call.StartsWith("GET /api/states/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task FindDevice_AsksHomeAssistant_WhenTheCacheHasNoEntry()
    {
        using var folder = new TempDirectory();
        var routes = new Dictionary<string, FakeRoute>
        {
            ["/api/states/switch.floor_heat"] = new FakeRoute(HttpStatusCode.OK, FloorHeatJson)
        };
        var (lookup, handler) = Create(folder, new StateCache(), routes);

        var device = await lookup.FindDeviceAsync("switch.floor_heat");

        Assert.Equal("Floor heating", device!.Name);
        Assert.Contains("GET /api/states/switch.floor_heat", handler.Calls);
    }

    [Fact]
    public async Task FindDevice_ReturnsNull_ForAnUnknownEntity()
    {
        using var folder = new TempDirectory();
        var routes = new Dictionary<string, FakeRoute>
        {
            ["/api/states/switch.nope"] = new FakeRoute(HttpStatusCode.NotFound, "{\"message\":\"Entity not found.\"}")
        };
        var (lookup, _) = Create(folder, new StateCache(), routes);

        Assert.Null(await lookup.FindDeviceAsync("switch.nope"));
    }

    [Fact]
    public async Task FindDevice_ReturnsNull_ForAnEntityThatIsNotADevice()
    {
        using var folder = new TempDirectory();
        var cache = new StateCache();
        cache.Load([EntityStates.Create("script.morning", "on")]);
        var (lookup, _) = Create(folder, cache, new Dictionary<string, FakeRoute>());

        Assert.Null(await lookup.FindDeviceAsync("script.morning"));
    }

    [Fact]
    public async Task FindDevice_ReadsProtectionFresh_FromTheStoredProfile()
    {
        // A device the user just protected must be protected at once. A snapshot from before would still allow it.
        using var folder = new TempDirectory();
        var cache = new StateCache();
        cache.Load([EntityStates.Create("switch.floor_heat", "on")]);
        var (lookup, _) = Create(folder, cache, new Dictionary<string, FakeRoute>());
        var store = new HomeStore(TestSettings.For(folder.Folder));

        Assert.False((await lookup.FindDeviceAsync("switch.floor_heat"))!.IsProtected);

        await store.SaveProfileAsync(new DeviceProfile { EntityId = "switch.floor_heat", IsProtected = true });

        Assert.True((await lookup.FindDeviceAsync("switch.floor_heat"))!.IsProtected);
    }

    [Fact]
    public async Task FindDevice_IsProtected_ForALockByDefault()
    {
        using var folder = new TempDirectory();
        var cache = new StateCache();
        cache.Load([EntityStates.Create("lock.garage", "locked")]);
        var (lookup, _) = Create(folder, cache, new Dictionary<string, FakeRoute>());

        Assert.True((await lookup.FindDeviceAsync("lock.garage"))!.IsProtected);
    }

    static (DeviceLookup Lookup, FakeHttpHandler Handler) Create(TempDirectory folder, StateCache cache, Dictionary<string, FakeRoute> routes)
    {
        var settings = TestSettings.For(folder.Folder);
        var handler = new FakeHttpHandler(HttpStatusCode.OK, "[]", routes);
        var homeAssistant = new HomeAssistantClient(new HttpClient(handler), settings);
        var lookup = new DeviceLookup(cache, homeAssistant, new HomeStore(settings));

        return (lookup, handler);
    }
}
