using Grubbling.HomeModel;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.HomeModel;

public sealed class HomeOverviewHelperTests
{
    [Fact]
    public void IsRelevant_KeepsPowerSensors_DropsPlainSensors_KeepsRawTodaySensors()
    {
        var powerSensor = EntityStates.Create("sensor.house_power", "1200", ("device_class", "power"));
        var plainSensor = EntityStates.Create("sensor.uptime", "42");
        var priceSensor = EntityStates.Create("sensor.nordpool_kwh_se3", "1.23", ("raw_today", "[]"));

        Assert.True(HomeOverview.IsRelevant(powerSensor));
        Assert.False(HomeOverview.IsRelevant(plainSensor));
        Assert.True(HomeOverview.IsRelevant(priceSensor));
    }

    [Theory]
    [InlineData("switch.floor_heat")]
    [InlineData("lock.garage")]
    public void IsRelevant_KeepsDevicesInRelevantDomains(string entityId)
    {
        var entity = EntityStates.Create(entityId);

        Assert.True(HomeOverview.IsRelevant(entity));
    }

    [Theory]
    [InlineData("door")]
    [InlineData("running")]
    public void IsRelevant_KeepsBinarySensorsWithUsefulDeviceClass(string deviceClass)
    {
        var entity = EntityStates.Create("binary_sensor.thing", "on", ("device_class", deviceClass));

        Assert.True(HomeOverview.IsRelevant(entity));
    }

    [Theory]
    [InlineData("connectivity")]
    [InlineData("update")]
    [InlineData(null)]
    public void IsRelevant_DropsBinarySensorsWithoutUsefulDeviceClass(string? deviceClass)
    {
        var attributes = deviceClass is null
            ? Array.Empty<(string, string)>()
            : new[] { ("device_class", deviceClass) };
        var entity = EntityStates.Create("binary_sensor.thing", "on", attributes);

        Assert.False(HomeOverview.IsRelevant(entity));
    }

    [Theory]
    [InlineData("sun.sun")]
    [InlineData("automation.morning")]
    [InlineData("script.reset")]
    public void IsRelevant_DropsOtherDomains(string entityId)
    {
        var entity = EntityStates.Create(entityId);

        Assert.False(HomeOverview.IsRelevant(entity));
    }

    [Fact]
    public void ResolveRoom_PrefersProfileRoom_OverHomeAssistantArea()
    {
        var profile = new DeviceProfile { EntityId = "switch.floor_heat", Room = "Bathroom" };

        var room = HomeOverview.ResolveRoom(profile, "Utility");

        Assert.Equal("Bathroom", room);
    }

    [Fact]
    public void ResolveRoom_UsesHomeAssistantArea_WhenProfileHasNoRoom()
    {
        var profile = new DeviceProfile { EntityId = "switch.floor_heat", Room = "  " };

        var room = HomeOverview.ResolveRoom(profile, "Utility");

        Assert.Equal("Utility", room);
    }

    [Fact]
    public void ResolveRoom_IsNull_WhenNeitherSaysAnything()
    {
        var room = HomeOverview.ResolveRoom(null, null);

        Assert.Null(room);
    }

    [Fact]
    public void ResolveProtected_UserAnswerWins_OverDomainDefault()
    {
        var profile = new DeviceProfile { EntityId = "lock.garage", IsProtected = false };

        var protectedNow = HomeOverview.ResolveProtected(profile, "lock");

        Assert.False(protectedNow);
    }

    [Fact]
    public void ResolveProtected_IsTrue_ForCoverByDefault()
    {
        // A garage door is a cover. Moving it by mistake is as costly as unlocking a door.
        var protectedNow = HomeOverview.ResolveProtected(null, "cover");

        Assert.True(protectedNow);
    }

    [Theory]
    [InlineData("lock", true)]
    [InlineData("alarm_control_panel", true)]
    [InlineData("cover", true)]
    [InlineData("switch", false)]
    public void ResolveProtected_UsesDomainDefault_WhenProfileSaysNothing(string domain, bool expected)
    {
        var profile = new DeviceProfile { EntityId = "x.y", IsProtected = null };

        var protectedNow = HomeOverview.ResolveProtected(profile, domain);

        Assert.Equal(expected, protectedNow);
    }
}
