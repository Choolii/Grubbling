using Grubbling.Agents;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Agents;

// Which suggestions the agent and its chat are shown: the open ones, and the ones decided in the last 7 days.
public sealed class AgentSuggestionSelectionTests
{
    static readonly DateTimeOffset Now = AgentRig.MorningUtc;

    [Fact]
    public void AnOpenSuggestion_IsShown_HoweverOldItIs()
    {
        var old = Suggestion("The floor takes 2 hours.", AgentSuggestionStatus.Open, Now.AddDays(-30));

        var shown = AgentSuggestionSelection.For([old], "sauna01", Now);

        Assert.Single(shown);
    }

    [Fact]
    public void ASuggestionDecidedWithin7Days_IsShown()
    {
        var saved = Suggestion("The floor takes 2 hours.", AgentSuggestionStatus.Used, Now.AddDays(-9), Now.AddDays(-6));

        var shown = AgentSuggestionSelection.For([saved], "sauna01", Now);

        Assert.Equal(AgentSuggestionStatus.Used, Assert.Single(shown).Status);
    }

    [Fact]
    public void ASuggestionDecidedMoreThan7DaysAgo_IsLeftOut()
    {
        var dismissed = Suggestion("The floor takes 2 hours.", AgentSuggestionStatus.Dismissed, Now.AddDays(-30), Now.AddDays(-8));

        var shown = AgentSuggestionSelection.For([dismissed], "sauna01", Now);

        Assert.Empty(shown);
    }

    // A suggestion answered before the decided time was kept has none, so the time it was made counts.
    [Fact]
    public void AnAnsweredSuggestionWithoutADecidedTime_UsesItsCreationTime()
    {
        var recent = Suggestion("The floor takes 2 hours.", AgentSuggestionStatus.Used, Now.AddDays(-2));
        var old = Suggestion("The bathroom takes 3 hours.", AgentSuggestionStatus.Used, Now.AddDays(-8));

        var shown = AgentSuggestionSelection.For([recent, old], "sauna01", Now);

        Assert.Equal(["The floor takes 2 hours."], shown.Select(item => item.Text));
    }

    [Fact]
    public void ATestRunsSuggestion_IsLeftOut()
    {
        var test = Suggestion("The floor takes 2 hours.", AgentSuggestionStatus.Open, Now);
        test.TestRun = true;

        var shown = AgentSuggestionSelection.For([test], "sauna01", Now);

        Assert.Empty(shown);
    }

    [Fact]
    public void AnotherAgentsSuggestion_IsLeftOut()
    {
        var other = Suggestion("The floor takes 2 hours.", AgentSuggestionStatus.Open, Now);
        other.AgentId = "alarm001";

        var shown = AgentSuggestionSelection.For([other], "sauna01", Now);

        Assert.Empty(shown);
    }

    [Fact]
    public void TheShownOnes_AreOldestFirst()
    {
        var newer = Suggestion("The bathroom takes 3 hours.", AgentSuggestionStatus.Open, Now.AddHours(-1));
        var older = Suggestion("The floor takes 2 hours.", AgentSuggestionStatus.Open, Now.AddHours(-2));

        var shown = AgentSuggestionSelection.For([newer, older], "sauna01", Now);

        Assert.Equal(["The floor takes 2 hours.", "The bathroom takes 3 hours."], shown.Select(item => item.Text));
    }

    static AgentSuggestion Suggestion(string text, string status, DateTimeOffset created, DateTimeOffset? decided = null)
    {
        return new AgentSuggestion
        {
            AgentId = "sauna01",
            AgentName = "Sauna watch",
            RunId = "run0001",
            Kind = AgentSuggestionKinds.Memory,
            Text = text,
            Reason = "The sauna was cold until 09:00.",
            Status = status,
            DecidedUtc = decided,
            CreatedUtc = created
        };
    }
}
