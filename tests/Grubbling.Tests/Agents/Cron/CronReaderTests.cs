using Grubbling.Agents;
using Xunit;

namespace Grubbling.Tests.Agents.Cron;

public sealed class CronReaderTests
{
    [Fact]
    public void AGoodAnswer_IsReadWithItsCronAndExplanation()
    {
        var answer = CronReader.Read("""{"cron":"0 7 * * 1-5","explanation":"Weekdays at 07:00.","problem":null}""", out var problem);

        Assert.NotNull(answer);
        Assert.Equal(string.Empty, problem);
        Assert.Equal("0 7 * * 1-5", answer.Cron);
        Assert.Equal("Weekdays at 07:00.", answer.Explanation);
        Assert.Null(answer.Problem);
    }

    // The cron is trimmed, so a space the AI left around it does not reach the form.
    [Fact]
    public void TheCron_IsTrimmed()
    {
        var answer = CronReader.Read("""{"cron":"  0 7 * * *  ","explanation":"Daily at 07:00.","problem":null}""", out _);

        Assert.Equal("0 7 * * *", answer!.Cron);
    }

    [Fact]
    public void AnExplanationLongerThanTheLimit_IsCut()
    {
        var longText = new string('x', 300);
        var answer = CronReader.Read($$"""{"cron":"0 7 * * *","explanation":"{{longText}}","problem":null}""", out _);

        Assert.Equal(CronReader.MaxExplanationLength, answer!.Explanation.Length);
    }

    // A local model may wrap its JSON in a code fence. The reader reads it the same as the bare JSON.
    [Fact]
    public void AFencedAnswer_IsRead()
    {
        var reply = "```json\n{\"cron\":\"0 7 * * *\",\"explanation\":\"Daily.\",\"problem\":null}\n```";

        var answer = CronReader.Read(reply, out _);

        Assert.Equal("0 7 * * *", answer!.Cron);
    }

    // The AI may say it cannot. Then there is no cron, and the reason is the problem the page shows.
    [Fact]
    public void AnAnswerThatCannotBeSaidInCron_KeepsTheAisReason()
    {
        var answer = CronReader.Read("""{"cron":null,"explanation":"","problem":"It depends on the weather."}""", out _);

        Assert.Null(answer!.Cron);
        Assert.Equal("It depends on the weather.", answer.Problem);
    }

    [Fact]
    public void AnAnswerWithNeitherCronNorReason_SaysSo()
    {
        var answer = CronReader.Read("""{}""", out _);

        Assert.Null(answer!.Cron);
        Assert.Equal("The AI gave no expression and no reason.", answer.Problem);
    }

    [Fact]
    public void TextThatIsNotJson_IsNoAnswer_WithTheReason()
    {
        var answer = CronReader.Read("Every morning at seven.", out var problem);

        Assert.Null(answer);
        Assert.NotEqual(string.Empty, problem);
    }

    [Fact]
    public void AnEmptyReply_IsNoAnswer_WithTheReason()
    {
        var answer = CronReader.Read("   ", out var problem);

        Assert.Null(answer);
        Assert.Equal("the reply is empty", problem);
    }
}
