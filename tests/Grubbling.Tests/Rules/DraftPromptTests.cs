using Grubbling.Rules;
using Xunit;

namespace Grubbling.Tests.Rules;

public sealed class DraftPromptTests
{
    // Friday 11:00 in the home's zone. The prompt shows the weekday, so the test checks that too.
    static readonly DateTimeOffset LocalNow = new(2026, 11, 6, 11, 0, 0, TimeSpan.FromHours(1));

    [Fact]
    public void Build_FillsBothPlaceholders_AndLeavesNone()
    {
        var text = DraftPrompt.Build("Room: Bathroom", LocalNow, "History line");

        Assert.DoesNotContain("{{", text);
        Assert.Contains("Room: Bathroom", text);
        Assert.Contains("Local time: 2026-11-06 11:00 Friday", text);
    }

    [Fact]
    public void Build_KeepsHomeTextLiteral_WhenItLooksLikeAPlaceholder()
    {
        // The home text comes from the user's notes. It is inserted last, so its braces are not filled in.
        var text = DraftPrompt.Build("- Note says {{NOW}}", LocalNow, string.Empty);

        Assert.Contains("- Note says {{NOW}}", text);
    }

    [Fact]
    public void Build_UsesThePromptFileShippedInTheBuild()
    {
        var text = DraftPrompt.Build("Room: Bathroom", LocalNow, string.Empty);

        Assert.Contains("You help people automate their home in Home Assistant.", text);
        Assert.Contains("Answer with ONLY a JSON object", text);
    }

    [Fact]
    public void Build_PutsTheHistoryAfterTheHome_AndBeforeTheTime()
    {
        var text = DraftPrompt.Build("Room: Bathroom", LocalNow, "- switch.floor_heat: 1 of 1 deadlines met");

        var home = text.IndexOf("Room: Bathroom", StringComparison.Ordinal);
        var history = text.IndexOf("- switch.floor_heat: 1 of 1 deadlines met", StringComparison.Ordinal);
        var now = text.IndexOf("Local time:", StringComparison.Ordinal);
        Assert.True(home < history && history < now);
        Assert.Contains("Recent history of this home. Use it to pick realistic times and hours.", text);
    }

    [Fact]
    public void Build_KeepsPlaceholdersInsideTheHistoryAndTheHome_LiteralInBothDirections()
    {
        // The home and the history both hold words from the user or the AI. A placeholder inside either is not filled in.
        var text = DraftPrompt.Build("- Note says {{HISTORY}}", LocalNow, "- Note from the AI says {{HOME}} and {{NOW}}");

        Assert.Contains("- Note says {{HISTORY}}", text);
        Assert.Contains("- Note from the AI says {{HOME}} and {{NOW}}", text);
    }

    [Fact]
    public void Build_TeachesTheAdjustmentKindAndTheAssumptions()
    {
        var text = DraftPrompt.Build("Room: Bathroom", LocalNow, string.Empty);

        Assert.Contains("an **adjustment**", text);
        Assert.Contains("### Adjustment", text);
        Assert.Contains("\"kind\": \"adjustment\"", text);
        Assert.Contains("\"assumptions\"", text);
        Assert.Contains("Never ask for a price limit", text);
    }

    [Fact]
    public void Build_TeachesTheWaterHeaterAndItsReadyTimes()
    {
        var text = DraftPrompt.Build("Room: Bathroom", LocalNow, string.Empty);

        Assert.Contains("#### Water heater", text);
        Assert.Contains("water_heater.varmvattenberedare", text);
        Assert.Contains("`readyBy` holds the times the user needs hot water.", text);
        Assert.Contains("\"readyAtLeast\": 45", text);
        Assert.Contains("a device with a temperature setting, such as a water heater", text);
    }
}
