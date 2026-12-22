using Grubbling.Llm;
using Xunit;

namespace Grubbling.Tests.Llm;

public sealed class ReplyCleanerTests
{
    [Fact]
    public void Clean_LeavesPlainJson_Alone()
    {
        Assert.Equal("{\"a\":1}", ReplyCleaner.Clean("  {\"a\":1}  "));
    }

    [Fact]
    public void Clean_RemovesJsonFence()
    {
        Assert.Equal("{\"a\":1}", ReplyCleaner.Clean("```json\n{\"a\":1}\n```"));
    }

    [Fact]
    public void Clean_RemovesFence_WithoutLanguageTag()
    {
        Assert.Equal("{\"a\":1}", ReplyCleaner.Clean("```\n{\"a\":1}\n```"));
    }

    [Fact]
    public void Clean_RemovesThinkBlock_EvenWhenItHoldsBraces()
    {
        // Local reasoning models think out loud first. Their braces must not confuse the cut.
        Assert.Equal("{\"a\":1}", ReplyCleaner.Clean("<think>maybe {a: 2}</think>\n{\"a\":1}"));
    }

    [Fact]
    public void Clean_RemovesThinkBlock_ThenFence()
    {
        Assert.Equal("{\"a\":1}", ReplyCleaner.Clean("<think>reasoning</think>\n```json\n{\"a\":1}\n```"));
    }

    [Fact]
    public void Clean_KeepsUnfinishedThinkBlock_SoTheParserReportsIt()
    {
        Assert.Equal("<think>no end", ReplyCleaner.Clean("<think>no end"));
    }

    [Fact]
    public void Clean_ReturnsEmpty_WhenOnlyAThinkBlockIsLeft()
    {
        Assert.Equal(string.Empty, ReplyCleaner.Clean("<think>only thinking</think>"));
    }
}
