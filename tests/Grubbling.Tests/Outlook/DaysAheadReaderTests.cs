using Grubbling.Outlook;
using Xunit;

namespace Grubbling.Tests.Outlook;

// The AI's look at the coming days is checked before it is kept: only the days it was given, known kinds, one entry a day.
public sealed class DaysAheadReaderTests
{
    static readonly DateOnly Today = new(2026, 12, 4);
    static readonly DateOnly LastDay = new(2026, 12, 10);
    static readonly DateOnly LastPriceDay = new(2026, 12, 5);

    [Fact]
    public void AGoodAnswer_IsKept_InDateOrder()
    {
        const string reply = """
            {"summary":"Helgen ser billigare ut.","days":[
              {"date":"2026-12-06","kind":"cheap","note":"Blåsig lördag","sure":false},
              {"date":"2026-12-04","kind":"expensive","note":"Dyr morgon","sure":false}]}
            """;

        var read = DaysAheadReader.Read(reply, Today, LastDay, LastPriceDay, out var problem);

        Assert.NotNull(read);
        Assert.Equal(string.Empty, problem);
        Assert.Equal("Helgen ser billigare ut.", read.Summary);
        Assert.Equal([Today, new DateOnly(2026, 12, 6)], read.Days.Select(day => day.Date));
        Assert.Equal((true, true), (read.Days[0].Published, read.Days[0].Sure));
        Assert.Equal((false, false), (read.Days[1].Published, read.Days[1].Sure));
    }

    [Theory]
    [InlineData("""{"date":"2026-12-03","kind":"cheap","note":"Yesterday"}""")]
    [InlineData("""{"date":"2026-12-11","kind":"cheap","note":"Beyond the forecast"}""")]
    [InlineData("""{"date":"2026-12-06","kind":"very cheap","note":"Unknown kind"}""")]
    [InlineData("""{"date":"6 December","kind":"cheap","note":"Not a date"}""")]
    [InlineData("null")]
    public void ADayThatCannotBeUsed_IsDropped(string day)
    {
        var read = DaysAheadReader.Read($$"""{"summary":"S","days":[{{day}}]}""", Today, LastDay, LastPriceDay, out _);

        Assert.NotNull(read);
        Assert.Empty(read.Days);
    }

    [Fact]
    public void ADateWrittenTwice_KeepsTheFirst()
    {
        const string reply = """{"summary":"S","days":[{"date":"2026-12-07","kind":"cheap","note":"First"},{"date":"2026-12-07","kind":"expensive","note":"Second"}]}""";

        var day = Assert.Single(DaysAheadReader.Read(reply, Today, LastDay, LastPriceDay, out _)!.Days);

        Assert.Equal("First", day.Note);
        Assert.True(day.Sure);
    }

    [Theory]
    [InlineData("""{"days":[]}""", "summary needs a short text")]
    [InlineData("not json", "")]
    [InlineData("", "the reply is empty")]
    public void AnAnswerWithoutASummary_IsNotUsed(string reply, string expected)
    {
        Assert.Null(DaysAheadReader.Read(reply, Today, LastDay, LastPriceDay, out var problem));
        Assert.NotEmpty(problem);
        if (expected.Length > 0)
        {
            Assert.Equal(expected, problem);
        }
    }
}
