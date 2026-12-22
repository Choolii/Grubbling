using Grubbling.HomeAssistant;
using Grubbling.Planner;
using Xunit;

namespace Grubbling.Tests.Planner;

public sealed class OnTimeTests
{
    static readonly DateTimeOffset Midnight = new(2026, 11, 6, 0, 0, 0, TimeSpan.Zero);

    // The hours the device was running in the window, added up from its running stretches.
    static decimal Hours(List<EntityState> history, DateTimeOffset fromUtc, DateTimeOffset toUtc)
    {
        return OnTime.HoursOf(OnTime.RunningBlocks(history, fromUtc, toUtc));
    }

    [Fact]
    public void Hours_AddsUpTheRunningTime()
    {
        var history = new List<EntityState>
        {
            State("off", At(0)),
            State("on", At(1)),
            State("off", At(3)),
            State("heat", At(5))
        };

        // 01:00 to 03:00 is two hours. The last state, heat from 05:00, runs until the end at 06:00: one more hour.
        var hours = Hours(history, At(0), At(6));

        Assert.Equal(3m, hours);
    }

    [Fact]
    public void Hours_CountsAStateThatStartedBeforeTheWindow_FromTheWindowStart()
    {
        var history = new List<EntityState>
        {
            State("heat", At(-2)),
            State("off", At(2))
        };

        var hours = Hours(history, At(0), At(4));

        Assert.Equal(2m, hours);
    }

    [Fact]
    public void Hours_LetsTheLastStateRunUntilTheEnd()
    {
        var history = new List<EntityState> { State("on", At(1)) };

        var hours = Hours(history, At(0), At(4));

        Assert.Equal(3m, hours);
    }

    [Fact]
    public void Hours_IgnoresStatesAfterTheEnd()
    {
        var history = new List<EntityState>
        {
            State("off", At(0)),
            State("on", At(5))
        };

        var hours = Hours(history, At(0), At(4));

        Assert.Equal(0m, hours);
    }

    [Fact]
    public void Hours_ReturnsHalfHoursAsDecimals()
    {
        var history = new List<EntityState>
        {
            State("on", At(0)),
            State("off", At(1, 30))
        };

        var hours = Hours(history, At(0), At(3));

        Assert.Equal(1.5m, hours);
    }

    [Theory]
    [InlineData("on")]
    [InlineData("heat")]
    [InlineData("eco")]
    [InlineData("electric")]
    public void Hours_CountsAnyOtherStateAsRunning(string state)
    {
        var history = new List<EntityState> { State(state, At(0)) };

        var hours = Hours(history, At(0), At(1));

        Assert.Equal(1m, hours);
    }

    [Theory]
    [InlineData("off")]
    [InlineData("OFF")]
    [InlineData("unavailable")]
    [InlineData("unknown")]
    [InlineData("idle")]
    [InlineData("")]
    public void Hours_DoesNotCountOffOrUnknownStates(string state)
    {
        var history = new List<EntityState> { State(state, At(0)) };

        var hours = Hours(history, At(0), At(1));

        Assert.Equal(0m, hours);
    }

    [Fact]
    public void Hours_IsZero_ForAnEmptyHistory()
    {
        var hours = Hours([], At(0), At(4));

        Assert.Equal(0m, hours);
    }

    static DateTimeOffset At(int hour, int minute = 0)
    {
        return Midnight.AddHours(hour).AddMinutes(minute);
    }

    static EntityState State(string state, DateTimeOffset lastChanged)
    {
        return new EntityState
        {
            EntityId = "switch.water_heater",
            State = state,
            LastChanged = lastChanged
        };
    }
}
