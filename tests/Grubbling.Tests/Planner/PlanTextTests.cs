using Grubbling.Executor;
using Grubbling.Planner;
using Xunit;

namespace Grubbling.Tests.Planner;

public sealed class PlanTextTests
{
    static readonly TimeZoneInfo Stockholm = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");

    [Fact]
    public void DayAndTime_NamesTheDayAndTheClockInTheHomesZone()
    {
        // Monday 2026-11-09 at 05:30 UTC is 06:30 in Stockholm.
        var text = PlanText.DayAndTime(new DateTimeOffset(2026, 11, 9, 5, 30, 0, TimeSpan.Zero), Stockholm);

        Assert.Equal("Mon 06:30", text);
    }

    [Fact]
    public void DayAndTime_NamesTheNextDay_WhenTheZoneIsAlreadyPastMidnight()
    {
        // Friday 2026-11-06 at 23:30 UTC is already Saturday 00:30 in Stockholm, so the day in the text is Saturday.
        var text = PlanText.DayAndTime(new DateTimeOffset(2026, 11, 6, 23, 30, 0, TimeSpan.Zero), Stockholm);

        Assert.Equal("Sat 00:30", text);
    }

    [Fact]
    public void Summary_NamesTheDayOfTheNextRun()
    {
        // The next run starts on Friday at 19:00 in Stockholm, which is 18:00 UTC.
        var actions = new List<PlannedAction>
        {
            new() { Service = "switch.turn_on", AtUtc = new DateTimeOffset(2026, 11, 6, 18, 0, 0, TimeSpan.Zero) },
            new() { Service = "switch.turn_off", AtUtc = new DateTimeOffset(2026, 11, 6, 20, 0, 0, TimeSpan.Zero) }
        };

        var summary = PlanText.Summary("Water heater", actions, Stockholm);

        Assert.Equal("Planned Water heater: 1 run, next at Fri 19:00.", summary);
    }
}
