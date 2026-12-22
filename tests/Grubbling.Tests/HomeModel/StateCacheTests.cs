using Grubbling.HomeModel;
using Grubbling.HomeAssistant;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.HomeModel;

public sealed class StateCacheTests
{
    static readonly DateTimeOffset Noon = new(2026, 11, 6, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Apply_IgnoresAnEventOlderThanTheCachedState()
    {
        // A snapshot can be loaded after an event that is newer than it. The older event must not undo the newer state.
        var cache = new StateCache();
        cache.Load([EntityStates.Create("switch.floor_heat", "on") with { LastChanged = Noon }]);

        cache.Apply(new StateChange(
            "switch.floor_heat",
            null,
            EntityStates.Create("switch.floor_heat", "off") with { LastChanged = Noon.AddMinutes(-5) },
            "ctx"));

        Assert.Equal("on", cache.Get("switch.floor_heat")!.State);
    }

    [Fact]
    public void Load_SwapsTheWholeMap_SoAReaderNeverSeesAHalfFilledCache()
    {
        var cache = new StateCache();
        cache.Load([EntityStates.Create("switch.floor_heat", "on"), EntityStates.Create("switch.water_heater", "on")]);

        cache.Load([EntityStates.Create("switch.floor_heat", "off")]);

        Assert.Equal("off", cache.Get("switch.floor_heat")!.State);
        Assert.Null(cache.Get("switch.water_heater"));
    }

    [Fact]
    public void Get_ReturnsNull_ForUnknownEntity()
    {
        var cache = new StateCache();

        Assert.Null(cache.Get("switch.nope"));
    }

    [Fact]
    public void Load_ReplacesEverythingAlreadyCached()
    {
        var cache = new StateCache();
        cache.Load([EntityStates.Create("switch.floor_heat", "on")]);

        cache.Load([EntityStates.Create("switch.water_heater", "off")]);

        Assert.Null(cache.Get("switch.floor_heat"));
        Assert.Equal("off", cache.Get("switch.water_heater")!.State);
    }

    [Fact]
    public void Apply_SetsTheNewState()
    {
        var cache = new StateCache();
        cache.Load([EntityStates.Create("switch.floor_heat", "off")]);

        cache.Apply(new StateChange("switch.floor_heat", EntityStates.Create("switch.floor_heat", "off"), EntityStates.Create("switch.floor_heat", "on"), "ctx"));

        Assert.Equal("on", cache.Get("switch.floor_heat")!.State);
    }

    [Fact]
    public void Apply_AddsAnEntityThatWasNotCachedBefore()
    {
        var cache = new StateCache();

        cache.Apply(new StateChange("light.kitchen", null, EntityStates.Create("light.kitchen", "on"), "ctx"));

        Assert.Equal("on", cache.Get("light.kitchen")!.State);
    }

    [Fact]
    public void Apply_RemovesTheEntity_WhenNewStateIsNull()
    {
        var cache = new StateCache();
        cache.Load([EntityStates.Create("light.kitchen", "on")]);

        cache.Apply(new StateChange("light.kitchen", EntityStates.Create("light.kitchen", "on"), null, "ctx"));

        Assert.Null(cache.Get("light.kitchen"));
    }
}
