using Grubbling.Agents;
using Xunit;

namespace Grubbling.Tests.Agents;

public sealed class AgentDueTests
{
    static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");

    // 2026-11-06 is a Friday.
    static readonly DateTime FridayMorning = new(2026, 11, 6, 6, 30, 0);

    [Fact]
    public void AnAgentIsDueAtItsMinute()
    {
        var agent = Agent("06:30");

        Assert.True(IsDue(agent, FridayMorning));
    }

    [Fact]
    public void TheSecondsOfTheMinuteDoNotChangeTheAnswer()
    {
        var agent = Agent("06:30");

        Assert.True(IsDue(agent, FridayMorning.AddSeconds(45)));
    }

    [Fact]
    public void AnAgentIsNotDueOneMinuteBefore()
    {
        var agent = Agent("06:30");

        Assert.False(IsDue(agent, FridayMorning.AddMinutes(-1)));
    }

    [Fact]
    public void AnAgentIsNotDueOneMinuteAfter()
    {
        var agent = Agent("06:30");

        Assert.False(IsDue(agent, FridayMorning.AddMinutes(1)));
    }

    [Fact]
    public void ADayListWithoutToday_IsNotDue()
    {
        var agent = Agent("06:30", "mon", "wed");

        Assert.False(IsDue(agent, FridayMorning));
    }

    [Fact]
    public void ADayListWithToday_IsDue()
    {
        var agent = Agent("06:30", "mon", "fri");

        Assert.True(IsDue(agent, FridayMorning));
    }

    [Fact]
    public void NoDaysMeansEveryDay()
    {
        var agent = Agent("06:30");

        Assert.True(IsDue(agent, FridayMorning));
    }

    [Fact]
    public void APausedAgentIsNeverDue()
    {
        var agent = Agent("06:30");
        agent.Status = AgentStatus.Paused;

        Assert.False(IsDue(agent, FridayMorning));
    }

    [Fact]
    public void AnAgentWithAnotherTimeInTheListIsDueAtEither()
    {
        var agent = Agent("07:00");
        agent.Schedule.Add(new AgentSchedule { At = "06:30" });

        Assert.True(IsDue(agent, FridayMorning));
    }

    [Fact]
    public void ABrokenTimeIsNeverDue()
    {
        var agent = Agent("6:30");

        Assert.False(IsDue(agent, FridayMorning));
    }

    [Fact]
    public void AnAgentWithACronIsDueWhenTheCronIsDue()
    {
        var agent = Agent("07:00");
        agent.Cron = "*/15 6-7 * * *";

        Assert.True(IsDue(agent, FridayMorning));
        Assert.False(IsDue(agent, FridayMorning.AddMinutes(1)));
    }

    [Fact]
    public void APausedAgentWithACronIsNeverDue()
    {
        var agent = Agent("07:00");
        agent.Cron = "*/15 * * * *";
        agent.Status = AgentStatus.Paused;

        Assert.False(IsDue(agent, FridayMorning));
    }

    // The rows are local, so a local time is turned into the instant it is in the home's zone before the check.
    static bool IsDue(Agent agent, DateTime localTime)
    {
        var utc = new DateTimeOffset(localTime, Zone.GetUtcOffset(localTime));
        return AgentDue.IsDue(agent, utc, Zone);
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
