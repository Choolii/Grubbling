using Grubbling.Agents;
using Grubbling.DayPlans;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Executor;

// The log is in English, so every prompt whose answer is written to it has to ask for English.
public sealed class LogLanguageTests
{
    [Theory]
    [InlineData("Grubbling.DayPlan.md", "Write the outlook and the reasons in English")]
    [InlineData("Grubbling.DaysAhead.md", "Write the summary and the notes in English")]
    [InlineData("Grubbling.LearnPriceSensor.md", "in English because it is written to the log")]
    public void APromptThatWritesToTheLog_AsksForEnglish(string resource, string text)
    {
        using var stream = typeof(DayPlanMaker).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"The prompt {resource} is not embedded.");
        using var reader = new StreamReader(stream);

        Assert.Contains(text, reader.ReadToEnd());
    }

    [Fact]
    public void AnAgent_IsToldToWriteWhatIsLoggedInEnglish()
    {
        var agent = AgentRig.WholeHomeAgent("write_note");

        var prompt = AgentPrompt.Build(agent, "Test run", DateTimeOffset.UtcNow, TimeZoneInfo.Utc);

        Assert.Contains("notifications and the reasons for actions in English", prompt);
    }
}
