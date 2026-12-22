using Grubbling.DayPlans;
using Xunit;

namespace Grubbling.Tests.DayPlans;

// The prompt is compiled in, and it asks for the parts the checks read. A missing part would make every answer fail.
public sealed class DayPlanPromptTests
{
    [Fact]
    public void Prompt_IsEmbedded_InTheBuild()
    {
        using var stream = typeof(DayPlanMaker).Assembly.GetManifestResourceStream("Grubbling.DayPlan.md");

        Assert.NotNull(stream);
    }

    [Theory]
    [InlineData("minValue")]
    [InlineData("maxValue")]
    [InlineData("guardBelow")]
    [InlineData("\"outlook\"")]
    [InlineData("\"steps\"")]
    [InlineData("\"watch\"")]
    [InlineData("instructionId")]
    [InlineData("\"event\"")]
    [InlineData("\"periods\"")]
    [InlineData("\"lessons\"")]
    [InlineData("\"kind\"")]
    [InlineData("\"readyBy\"")]
    [InlineData("\"readyAtLeast\"")]
    [InlineData("## A water heater")]
    [InlineData("\"currentTemperature\"")]
    [InlineData("\"earlierPlan\"")]
    [InlineData("\"daysAhead\"")]
    [InlineData("\"quota\"")]
    [InlineData("## Something that may wait")]
    [InlineData("Answer with ONLY this JSON object")]
    public void Prompt_AsksForWhatTheChecksRead(string text)
    {
        Assert.Contains(text, EmbeddedPrompt());
    }

    static string EmbeddedPrompt()
    {
        using var stream = typeof(DayPlanMaker).Assembly.GetManifestResourceStream("Grubbling.DayPlan.md")
            ?? throw new InvalidOperationException("The day plan prompt is not embedded.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
