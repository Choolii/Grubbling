using Grubbling.Agents;
using Xunit;

namespace Grubbling.Tests.Agents;

public sealed class AgentNextRunTests
{
    static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");

    // Friday 06:30 in Stockholm, which is 05:30 UTC.
    static readonly DateTimeOffset Now = new(2026, 11, 6, 5, 30, 0, TimeSpan.Zero);

    [Fact]
    public void ARow_RunsAtItsNextTime()
    {
        var agent = Agent("07:00");

        Assert.Equal(new DateTimeOffset(2026, 11, 6, 6, 0, 0, TimeSpan.Zero), AgentNextRun.Of(agent, Now, Zone));
    }

    [Fact]
    public void ARowWithDays_RunsOnItsNextDay()
    {
        var agent = Agent("07:00", "mon");

        // Monday 2026-11-09 07:00 in Stockholm is 06:00 UTC.
        Assert.Equal(new DateTimeOffset(2026, 11, 9, 6, 0, 0, TimeSpan.Zero), AgentNextRun.Of(agent, Now, Zone));
    }

    // When the row's time has gone by, the next one is on the next day that the row names.
    [Fact]
    public void ARowThatHasPassedToday_RunsTomorrow()
    {
        var agent = Agent("06:00");

        Assert.Equal(new DateTimeOffset(2026, 11, 7, 5, 0, 0, TimeSpan.Zero), AgentNextRun.Of(agent, Now, Zone));
    }

    [Fact]
    public void ACron_RunsAtItsNextMinute()
    {
        var agent = new Agent { Name = "Heater", Mission = "Watch.", Cron = "*/15 6-21 * * 1-5" };

        // 06:45 in Stockholm is 05:45 UTC.
        Assert.Equal(new DateTimeOffset(2026, 11, 6, 5, 45, 0, TimeSpan.Zero), AgentNextRun.Of(agent, Now, Zone));
    }

    [Fact]
    public void TheCron_WhenItIsFirst_IsTheNextRun()
    {
        var agent = Agent("07:00");
        agent.Cron = "*/20 * * * *";

        // 06:40 in Stockholm is 05:40 UTC, before the 07:00 row.
        Assert.Equal(new DateTimeOffset(2026, 11, 6, 5, 40, 0, TimeSpan.Zero), AgentNextRun.Of(agent, Now, Zone));
    }

    [Fact]
    public void TheRow_WhenItIsFirst_IsTheNextRun()
    {
        var agent = Agent("06:45");
        agent.Cron = "0 9 * * *";

        Assert.Equal(new DateTimeOffset(2026, 11, 6, 5, 45, 0, TimeSpan.Zero), AgentNextRun.Of(agent, Now, Zone));
    }

    // In spring 2026 the clock skips 02:00 to 03:00 on 29 March, so a row at 02:30 has no run that day. The next one is the
    // day after, at its own time.
    [Fact]
    public void ARowAtATimeTheClockSkips_IsNotReturnedForThatDay()
    {
        var agent = Agent("02:30");
        var noon = new DateTimeOffset(2026, 3, 28, 11, 0, 0, TimeSpan.Zero);

        // 02:30 on 30 March is 00:30 UTC, because the clock is on summer time from the 29th.
        Assert.Equal(new DateTimeOffset(2026, 3, 30, 0, 30, 0, TimeSpan.Zero), AgentNextRun.Of(agent, noon, Zone));
    }

    [Fact]
    public void APausedAgent_HasNoNextRun()
    {
        var agent = Agent("07:00");
        agent.Status = AgentStatus.Paused;

        Assert.Null(AgentNextRun.Of(agent, Now, Zone));
    }

    // An agent with no times and no cron runs only when it is asked for, so nothing is next.
    [Fact]
    public void AnAgentThatRunsOnlyWhenAsked_HasNoNextRun()
    {
        var agent = new Agent { Name = "Ask me", Mission = "Look." };

        Assert.Null(AgentNextRun.Of(agent, Now, Zone));
    }

    static Agent Agent(string at, params string[] days)
    {
        return new Agent
        {
            Name = "Sauna watch",
            Mission = "Watch the sauna.",
            Schedule = [new AgentSchedule { At = at, Days = days.Length == 0 ? null : days.ToList() }]
        };
    }
}
