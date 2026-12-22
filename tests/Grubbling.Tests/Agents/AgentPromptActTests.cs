using Grubbling.Agents;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Agents;

// The paragraph about acting is added to the prompt only for an agent that has an act tool.
public sealed class AgentPromptActTests
{
    const string ActParagraph = "You may act on the devices listed for you, and only with the services listed. "
        + "Act only when your mission clearly calls for it and you have looked first. "
        + "Prefer a note, a notification or a suggestion when in doubt. "
        + "Every action needs a short reason a person understands. "
        + "Code checks every action, and some actions are asked of the user before they run; say so in your summary.";

    [Theory]
    [InlineData("call_service")]
    [InlineData("pause_instruction")]
    [InlineData("resume_instruction")]
    public void AnAgentWithAnActTool_IsToldHowToAct(string tool)
    {
        var agent = AgentRig.WholeHomeAgent("get_states", tool);

        Assert.Contains(ActParagraph, AgentPrompt.Build(agent, "Test run", DateTimeOffset.UtcNow, TimeZoneInfo.Utc));
    }

    [Fact]
    public void AnAgentWithoutAnActTool_IsNotToldAboutActing()
    {
        var agent = AgentRig.WholeHomeAgent("get_states", "notify");

        Assert.DoesNotContain("You may act on the devices", AgentPrompt.Build(agent, "Test run", DateTimeOffset.UtcNow, TimeZoneInfo.Utc));
    }
}
