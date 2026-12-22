using Grubbling.Agents;
using Xunit;

namespace Grubbling.Tests.Agents;

// The cron part of the agent's save checks. The rest of the checks are in AgentRulesTests.
public sealed class AgentCronRulesTests
{
    static readonly HashSet<string> Tools = ["get_states"];

    static readonly HashSet<string> Models = [];

    static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");

    static readonly CronClock Clock = new(Zone, new DateTimeOffset(2026, 11, 6, 5, 30, 0, TimeSpan.Zero));

    [Fact]
    public void AValidCron_HasNoProblem()
    {
        var agent = Valid("0 7 * * *");

        Assert.Null(AgentRules.FindProblem(agent, Tools, Models, cronClock: Clock));
    }

    [Fact]
    public void AnAgentWithoutACron_NeedsNoClock()
    {
        Assert.Null(AgentRules.FindProblem(Valid(null), Tools, Models));
    }

    // Without the home's zone the cap cannot be counted, so the save waits for the zone rather than guessing it.
    [Fact]
    public void ACron_WithoutTheHomesZone_IsRefusedForNow()
    {
        var agent = Valid("0 7 * * *");

        Assert.Equal(
            "Grubbling has not read the home's time zone yet. Try again in a minute.",
            AgentRules.FindProblem(agent, Tools, Models));
    }

    [Fact]
    public void ACron_ThatIsNotCron_IsRefusedWithTheReason()
    {
        var agent = Valid("every morning");

        var problem = AgentRules.FindProblem(agent, Tools, Models, cronClock: Clock);

        Assert.StartsWith("This is not a cron expression: ", problem);
    }

    [Fact]
    public void ACron_MoreRunsThanTheAgentMay_IsRefused()
    {
        var agent = Valid("*/10 * * * *");
        agent.MaxRunsPerDay = 24;

        Assert.Equal(
            "This runs 144 times a day, more than the agent's limit of 24. Raise the limit or pick a sparser schedule.",
            AgentRules.FindProblem(agent, Tools, Models, cronClock: Clock));
    }

    static Agent Valid(string? cron)
    {
        return new Agent
        {
            Name = "Heater",
            Mission = "Watch the heater.",
            Scope = new AgentScope { WholeHome = true },
            Cron = cron
        };
    }
}
