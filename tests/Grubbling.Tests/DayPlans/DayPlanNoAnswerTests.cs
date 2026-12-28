using System.Net;
using Grubbling.DayPlans;
using Xunit;

namespace Grubbling.Tests.DayPlans;

// When the AI gives no day plan, the timeline says why, so a rate limit can be told from a slow model.
public sealed class DayPlanNoAnswerTests
{
    [Fact]
    public void AnErrorFromTheProvider_IsNamedInTheSentence()
    {
        var ex = new HttpRequestException("LLM request failed with status 429: {\"error\": \"rate limit\"}", null, HttpStatusCode.TooManyRequests);

        var text = DayPlanMaker.NoAnswerText(ex, 120);

        Assert.Equal("The AI did not answer (LLM request failed with status 429: {\"error\": \"rate limit\"}).", text);
    }

    [Fact]
    public void ATimeout_SaysHowLongItWaited()
    {
        var text = DayPlanMaker.NoAnswerText(new TaskCanceledException(), 120);

        Assert.Equal("The AI did not answer within 120 s.", text);
    }

    [Fact]
    public void ALongError_IsCut()
    {
        var ex = new HttpRequestException(new string('x', 500));

        var text = DayPlanMaker.NoAnswerText(ex, 120);

        Assert.Contains("x…)", text);
        Assert.True(text.Length < 250);
    }
}
