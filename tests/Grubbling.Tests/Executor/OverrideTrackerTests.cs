using System.Text.Json;
using Grubbling.Executor;
using Grubbling.HomeAssistant;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Executor;

public sealed class OverrideTrackerTests
{
    static readonly DateTimeOffset NowUtc = InstructionRig.NowUtc;

    [Fact]
    public void IsManualChange_IsTrue_WhenValueChangedAndGrubblingDidNotCall()
    {
        using var folder = new TempDirectory();
        var tracker = CreateTracker(folder);

        Assert.True(tracker.IsManualChange(Change("off", "on", NowUtc)));
    }

    [Fact]
    public void IsManualChange_IsFalse_WhenOnlyAttributesChanged()
    {
        using var folder = new TempDirectory();
        var tracker = CreateTracker(folder);

        Assert.False(tracker.IsManualChange(Change("on", "on", NowUtc)));
    }

    [Fact]
    public void IsManualChange_IsFalse_WhenGrubblingCalledRecently()
    {
        using var folder = new TempDirectory();
        var tracker = CreateTracker(folder);
        tracker.RememberOwnCall("switch.floor_heat", NowUtc);

        Assert.False(tracker.IsManualChange(Change("off", "on", NowUtc.AddSeconds(29))));
    }

    [Fact]
    public void IsManualChange_IsTrue_WhenGrubblingCalledThirtySecondsOrMoreBefore()
    {
        using var folder = new TempDirectory();
        var tracker = CreateTracker(folder);
        tracker.RememberOwnCall("switch.floor_heat", NowUtc);

        // Exactly 30 seconds after our call is already outside the window, so the change counts as manual.
        Assert.True(tracker.IsManualChange(Change("off", "on", NowUtc.AddSeconds(30))));
    }

    [Fact]
    public void IsManualChange_JudgesWhenTheValueChanged_NotWhenTheEventIsHandled()
    {
        // Our call at t0. The event says the value changed at t0+1s, but it is only handled at t0+40s, for example
        // because a rule was running. Judged by handling time it would look manual. Judged by when it changed, it is ours.
        using var folder = new TempDirectory();
        var time = new ManualTimeProvider(NowUtc.AddSeconds(40));
        var tracker = new OverrideTracker(TestSettings.For(folder.Folder), time);
        tracker.RememberOwnCall("switch.floor_heat", NowUtc);

        Assert.False(tracker.IsManualChange(Change("off", "on", NowUtc.AddSeconds(1))));
    }

    [Fact]
    public void IsManualChange_IsFalse_WhenTheEntityAppearedOrDisappeared()
    {
        using var folder = new TempDirectory();
        var tracker = CreateTracker(folder);
        var appeared = new StateChange("switch.floor_heat", null, Entity("on", NowUtc), "ctx");
        var removed = new StateChange("switch.floor_heat", Entity("on", NowUtc), null, "ctx");

        Assert.False(tracker.IsManualChange(appeared));
        Assert.False(tracker.IsManualChange(removed));
    }

    [Theory]
    [InlineData("unavailable", "on")]
    [InlineData("on", "unavailable")]
    [InlineData("unknown", "off")]
    [InlineData("off", "UNKNOWN")]
    public void IsManualChange_IsFalse_WhenEitherSideIsUnavailableOrUnknown(string oldState, string newState)
    {
        // A restart or a dropped connection makes devices go unavailable and back. That is not a person's change.
        using var folder = new TempDirectory();
        var tracker = CreateTracker(folder);

        Assert.False(tracker.IsManualChange(Change(oldState, newState, NowUtc)));
    }

    [Fact]
    public void IsManualChange_IsFalse_WhenOnlyTheCaseOfTheStateChanged()
    {
        using var folder = new TempDirectory();
        var tracker = CreateTracker(folder);

        Assert.False(tracker.IsManualChange(Change("on", "ON", NowUtc)));
    }

    [Fact]
    public async Task StartOverride_IsOverridden_UntilTheEndTime()
    {
        using var folder = new TempDirectory();
        var tracker = CreateTracker(folder);
        var until = NowUtc.AddHours(1);
        await tracker.StartOverrideAsync("switch.floor_heat", until);

        Assert.True(await tracker.IsOverriddenAsync("switch.floor_heat", NowUtc));
        Assert.True(await tracker.IsOverriddenAsync("switch.floor_heat", until.AddSeconds(-1)));
        Assert.False(await tracker.IsOverriddenAsync("switch.floor_heat", until));
        Assert.False(await tracker.IsOverriddenAsync("switch.water_heater", NowUtc));
    }

    [Fact]
    public async Task StartOverride_ReplacesTheEarlierOverrideForTheSameDevice()
    {
        using var folder = new TempDirectory();
        var tracker = CreateTracker(folder);
        await tracker.StartOverrideAsync("switch.floor_heat", NowUtc.AddHours(1));
        await tracker.StartOverrideAsync("switch.floor_heat", NowUtc.AddHours(5));

        var active = Assert.Single(await tracker.ActiveOverridesAsync(NowUtc));
        Assert.Equal(NowUtc.AddHours(5), active.UntilUtc);
    }

    [Fact]
    public async Task ActiveOverrides_ListsOnlyOverridesThatHaveNotEnded()
    {
        using var folder = new TempDirectory();
        var tracker = CreateTracker(folder);
        await tracker.StartOverrideAsync("switch.floor_heat", NowUtc.AddHours(1));

        var active = await tracker.ActiveOverridesAsync(NowUtc);

        var item = Assert.Single(active);
        Assert.Equal("switch.floor_heat", item.EntityId);
        Assert.Equal(NowUtc.AddHours(1), item.UntilUtc);
    }

    [Fact]
    public async Task StartOverride_DropsExpiredOverridesFromTheFile()
    {
        using var folder = new TempDirectory();
        var tracker = CreateTracker(folder);
        await tracker.StartOverrideAsync("switch.water_heater", NowUtc.AddMinutes(-1));

        await tracker.StartOverrideAsync("switch.floor_heat", NowUtc.AddHours(1));

        var json = File.ReadAllText(Path.Combine(folder.Folder, "overrides.json"));
        Assert.DoesNotContain("switch.water_heater", json);
        Assert.Contains("switch.floor_heat", json);
    }

    [Fact]
    public async Task ClearAsync_RemovesTheOverride_AndSaysWhetherOneExisted()
    {
        using var folder = new TempDirectory();
        var tracker = CreateTracker(folder);
        await tracker.StartOverrideAsync("switch.floor_heat", NowUtc.AddHours(1));

        var first = await tracker.ClearAsync("switch.floor_heat");
        var second = await tracker.ClearAsync("switch.floor_heat");

        Assert.True(first);
        Assert.False(second);
        Assert.False(await tracker.IsOverriddenAsync("switch.floor_heat", NowUtc));
    }

    [Fact]
    public async Task Overrides_SurviveARestart()
    {
        using var folder = new TempDirectory();
        var settings = TestSettings.For(folder.Folder);
        await new OverrideTracker(settings, new FixedTimeProvider(NowUtc)).StartOverrideAsync("switch.floor_heat", NowUtc.AddHours(1));

        // A new tracker reads the same file, as after a restart.
        var restarted = new OverrideTracker(settings, new FixedTimeProvider(NowUtc));

        Assert.True(await restarted.IsOverriddenAsync("switch.floor_heat", NowUtc));
    }

    [Fact]
    public void DefaultLength_IsThreeHours()
    {
        Assert.Equal(TimeSpan.FromHours(3), OverrideTracker.DefaultLength);
        Assert.Equal(NowUtc.AddHours(3), OverrideTracker.DefaultUntil(NowUtc));
    }

    // A climate's state is its mode, so a setpoint change is seen in its temperature attribute.
    [Fact]
    public void IsManualChange_IsTrue_WhenAPersonChangedTheSetpointOfAClimate()
    {
        using var folder = new TempDirectory();
        var tracker = CreateTracker(folder);

        Assert.True(tracker.IsManualChange(Setpoint("climate.heat_pump", 20, 22, NowUtc)));
    }

    [Fact]
    public void IsManualChange_IsFalse_WhenGrubblingChangedTheSetpointOfAClimate()
    {
        using var folder = new TempDirectory();
        var tracker = CreateTracker(folder);
        tracker.RememberOwnCall("climate.heat_pump", NowUtc);

        Assert.False(tracker.IsManualChange(Setpoint("climate.heat_pump", 20, 18, NowUtc.AddSeconds(5))));
    }

    // Home Assistant leaves last_changed alone when only an attribute changes, so the time of a setpoint change is last_updated.
    [Fact]
    public void IsManualChange_IsTrue_WhenAPersonChangesTheSetpointLongAfterGrubblingsCall()
    {
        using var folder = new TempDirectory();
        var tracker = CreateTracker(folder);
        tracker.RememberOwnCall("climate.heat_pump", NowUtc);

        var change = Setpoint("climate.heat_pump", 18, 22, NowUtc.AddHours(1));

        Assert.True(tracker.IsManualChange(change with { NewState = change.NewState! with { LastChanged = NowUtc.AddHours(-5), LastUpdated = NowUtc.AddHours(1) } }));
    }

    [Fact]
    public void IsManualChange_IsFalse_WhenGrubblingsSetpointCallLeavesLastChangedOld()
    {
        using var folder = new TempDirectory();
        var tracker = CreateTracker(folder);
        tracker.RememberOwnCall("climate.heat_pump", NowUtc);

        var change = Setpoint("climate.heat_pump", 20, 18, NowUtc.AddSeconds(2));

        Assert.False(tracker.IsManualChange(change with { NewState = change.NewState! with { LastChanged = NowUtc.AddHours(-5), LastUpdated = NowUtc.AddSeconds(2) } }));
    }

    [Fact]
    public void IsManualChange_IsFalse_WhenATemperatureAttributeChangesOnADeviceThatHasNoSetpoint()
    {
        using var folder = new TempDirectory();
        var tracker = CreateTracker(folder);

        Assert.False(tracker.IsManualChange(Setpoint("switch.floor_heat", 20, 22, NowUtc)));
    }

    static StateChange Setpoint(string entityId, decimal from, decimal to, DateTimeOffset changedUtc)
    {
        return new StateChange(entityId, Heat(entityId, from, changedUtc.AddMinutes(-1)), Heat(entityId, to, changedUtc), "ctx");
    }

    static EntityState Heat(string entityId, decimal target, DateTimeOffset changedUtc)
    {
        return new EntityState
        {
            EntityId = entityId,
            State = "heat",
            Attributes = new Dictionary<string, JsonElement> { ["temperature"] = JsonSerializer.SerializeToElement(target) },
            LastChanged = changedUtc
        };
    }

    static OverrideTracker CreateTracker(TempDirectory folder)
    {
        return new OverrideTracker(TestSettings.For(folder.Folder), new FixedTimeProvider(NowUtc));
    }

    static EntityState Entity(string state, DateTimeOffset changedUtc)
    {
        return EntityStates.Create("switch.floor_heat", state) with { LastChanged = changedUtc };
    }

    static StateChange Change(string oldState, string newState, DateTimeOffset changedUtc)
    {
        return new StateChange(
            "switch.floor_heat",
            Entity(oldState, changedUtc.AddMinutes(-1)),
            Entity(newState, changedUtc),
            "ctx");
    }
}
