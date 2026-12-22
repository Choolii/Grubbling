using Grubbling.Agents;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Agents;

// The suggestions in the prompt: the agent is told what is waiting for the user and what the user decided, so it does not repeat itself.
public sealed class AgentPromptSuggestionsTests
{
    [Fact]
    public void WithoutSuggestions_TheSectionIsLeftOut()
    {
        var prompt = AgentPrompt.Build(AgentRig.WholeHomeAgent(), "Test run", AgentRig.MorningUtc, AgentRig.Zone);

        Assert.DoesNotContain("Your suggestions", prompt);
    }

    [Fact]
    public void WithSuggestions_ListsWhatIsWaitingAndWhatTheUserDecided_OldestFirst()
    {
        var agent = AgentRig.WholeHomeAgent();
        var suggestions = new List<AgentSuggestion>
        {
            Suggestion(agent, "The floor takes 2 hours.", AgentSuggestionStatus.Open, AgentRig.MorningUtc.AddHours(-1)),
            Suggestion(agent, "The bathroom takes 3 hours.", AgentSuggestionStatus.Used, AgentRig.MorningUtc.AddDays(-2)),
            Suggestion(agent, "The garage door is loud.", AgentSuggestionStatus.Dismissed, AgentRig.MorningUtc.AddDays(-3))
        };

        var prompt = AgentPrompt.Build(agent, "Test run", AgentRig.MorningUtc, AgentRig.Zone, null, null, suggestions);

        Assert.Contains(
            "Your suggestions (newest last):\n"
            + "- memory: The garage door is loud. (dismissed by the user)\n"
            + "- memory: The bathroom takes 3 hours. (saved by the user)\n"
            + "- memory: The floor takes 2 hours. (waiting for the user)",
            prompt);
    }

    // At most 10 are listed: the newest decided ones make room. A suggestion still waiting is always listed, however old it is,
    // so the agent does not suggest it again.
    [Fact]
    public void WithMoreThan10_ListsTheWaitingOnes_AndTheNewest9Decided()
    {
        var agent = AgentRig.WholeHomeAgent();
        var suggestions = new List<AgentSuggestion>
        {
            Suggestion(agent, "Still waiting.", AgentSuggestionStatus.Open, AgentRig.MorningUtc.AddDays(-20))
        };
        for (var number = 1; number <= 12; number++)
        {
            suggestions.Add(Suggestion(agent, $"Decided {number:00}.", AgentSuggestionStatus.Dismissed, AgentRig.MorningUtc.AddHours(-number)));
        }

        var prompt = AgentPrompt.Build(agent, "Test run", AgentRig.MorningUtc, AgentRig.Zone, null, null, suggestions);

        Assert.Contains("- memory: Still waiting. (waiting for the user)", prompt);
        Assert.Contains("Decided 01.", prompt);
        Assert.Contains("Decided 09.", prompt);
        Assert.DoesNotContain("Decided 10.", prompt);
        Assert.Equal(10, prompt.Split('\n').Count(line => line.StartsWith("- memory", StringComparison.Ordinal)));
    }

    // Every run is told, so a run that is not a chat run also sees its suggestions.
    [Fact]
    public async Task AScheduledRun_IsToldItsSuggestions()
    {
        await using var rig = new AgentRig();
        var agent = AgentRig.WholeHomeAgent();
        await rig.Get<AgentSuggestionStore>().AddAsync(
            Suggestion(agent, "The floor takes 2 hours.", AgentSuggestionStatus.Open, rig.Time.Now.AddHours(-1)));
        rig.Replies(FakeLlm.ToolReply("Ok.", 1, 1));

        await rig.Get<AgentRunner>().RunAsync(agent, "Scheduled 07:00", true, CancellationToken.None);

        Assert.Contains("Your suggestions (newest last)", rig.App.LlmHandler.Body);
        Assert.Contains("- memory: The floor takes 2 hours. (waiting for the user)", rig.App.LlmHandler.Body);
    }

    static AgentSuggestion Suggestion(Agent agent, string text, string status, DateTimeOffset created)
    {
        return new AgentSuggestion
        {
            AgentId = agent.Id,
            AgentName = agent.Name,
            RunId = "run0001",
            Kind = AgentSuggestionKinds.Memory,
            Text = text,
            Reason = "The sauna was cold until 09:00.",
            Status = status,
            CreatedUtc = created
        };
    }
}
