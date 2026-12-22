using Grubbling.HomeAssistant;
using Grubbling.Inventory;
using Xunit;

namespace Grubbling.Tests.Inventory;

// The alive line says whether an entity is fine, unavailable, or silent for a week. Dates are read in the home's zone.
public sealed class EntityAliveTests
{
    static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");

    static readonly DateTimeOffset Now = new(2026, 11, 12, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Describe_IsOk_ForAWorkingEntity()
    {
        var entity = Entity("switch.floor_heat", "on", Now, Now);

        Assert.Equal("ok", EntityAlive.Describe(entity, Now, Zone));
    }

    [Theory]
    [InlineData("unavailable")]
    [InlineData("unknown")]
    public void Describe_NamesTheDayItBecameUnavailable(string state)
    {
        var since = new DateTimeOffset(2026, 11, 5, 10, 0, 0, TimeSpan.Zero);
        var entity = Entity("switch.floor_heat", state, since, Now);

        Assert.Equal("unavailable since 5 Nov", EntityAlive.Describe(entity, Now, Zone));
    }

    [Fact]
    public void Describe_SaysASensorIsSilent_WhenItHasNotUpdatedForAWeek()
    {
        var lastUpdated = Now.AddDays(-8);
        var entity = Entity("sensor.outdoor", "3.2", lastUpdated, lastUpdated);

        Assert.Equal("silent since 4 Nov", EntityAlive.Describe(entity, Now, Zone));
    }

    [Fact]
    public void Describe_IsOk_ForASensorThatUpdatedSixDaysAgo()
    {
        var lastUpdated = Now.AddDays(-6);
        var entity = Entity("sensor.outdoor", "3.2", lastUpdated, lastUpdated);

        Assert.Equal("ok", EntityAlive.Describe(entity, Now, Zone));
    }

    // Only sensors are called silent. A switch that has stayed off for a week is working.
    [Fact]
    public void Describe_IsOk_ForASwitchThatHasNotChangedForAWeek()
    {
        var lastUpdated = Now.AddDays(-30);
        var entity = Entity("switch.spare", "off", lastUpdated, lastUpdated);

        Assert.Equal("ok", EntityAlive.Describe(entity, Now, Zone));
    }

    static EntityState Entity(string entityId, string state, DateTimeOffset lastChanged, DateTimeOffset lastUpdated)
    {
        return new EntityState
        {
            EntityId = entityId,
            State = state,
            LastChanged = lastChanged,
            LastUpdated = lastUpdated
        };
    }
}
