using Grubbling.Reviews;
using Xunit;

namespace Grubbling.Tests.Reviews;

// The AI's answer for a day's note, checked by code. Nothing the AI wrote is shown unchecked.
public sealed class ReviewNoteReaderTests
{
    static readonly HashSet<string> Active = ["abc12345", "def67890"];

    [Fact]
    public void Read_GivesTheNoteAndTheSuggestions_ForAGoodAnswer()
    {
        var reply = """{"note":"The water heater was ready every day.","suggestions":[{"text":"Move the deadline to 06:00.","instructionId":"abc12345"}]}""";

        var note = ReviewNoteReader.Read(reply, Active, out var problem);

        Assert.NotNull(note);
        Assert.Equal(string.Empty, problem);
        Assert.Equal("The water heater was ready every day.", note.Note);
        var suggestion = Assert.Single(note.Suggestions);
        Assert.Equal(new ReviewSuggestion("Move the deadline to 06:00.", "abc12345"), suggestion);
    }

    [Fact]
    public void Read_SetsAnUnknownInstructionIdToNull()
    {
        var reply = """{"note":"Fine.","suggestions":[{"text":"Run it longer.","instructionId":"zzz99999"}]}""";

        var note = ReviewNoteReader.Read(reply, Active, out _);

        Assert.Null(Assert.Single(note!.Suggestions).InstructionId);
    }

    [Fact]
    public void Read_SkipsAnEmptyEntryInTheSuggestions()
    {
        var reply = """{"note":"Fine.","suggestions":[null,{"text":"One"}]}""";

        var note = ReviewNoteReader.Read(reply, Active, out _);

        Assert.Equal(["One"], note!.Suggestions.Select(suggestion => suggestion.Text));
    }

    [Fact]
    public void Read_CutsMoreThanThreeSuggestionsToThree()
    {
        var reply = """{"note":"Fine.","suggestions":[{"text":"One"},{"text":"Two"},{"text":"Three"},{"text":"Four"}]}""";

        var note = ReviewNoteReader.Read(reply, Active, out _);

        Assert.Equal(["One", "Two", "Three"], note!.Suggestions.Select(suggestion => suggestion.Text));
    }

    [Fact]
    public void Read_CutsTheNoteTo500Characters_AndEachSuggestionTo300()
    {
        var reply = $"{{\"note\":\"{new string('n', 600)}\",\"suggestions\":[{{\"text\":\"{new string('s', 400)}\"}}]}}";

        var note = ReviewNoteReader.Read(reply, Active, out _);

        Assert.Equal(ReviewNoteReader.MaxNoteLength, note!.Note.Length);
        Assert.Equal(ReviewNoteReader.MaxSuggestionLength, Assert.Single(note.Suggestions).Text.Length);
    }

    [Fact]
    public void Read_GivesNoSuggestions_WhenTheListIsEmpty()
    {
        var note = ReviewNoteReader.Read("""{"note":"Everything worked.","suggestions":[]}""", Active, out _);

        Assert.Empty(note!.Suggestions);
    }

    [Fact]
    public void Read_DropsBlankSuggestions_BeforeCountingThree()
    {
        var reply = """{"note":"Fine.","suggestions":[{"text":"  "},{"text":"One"},{"text":"Two"},{"text":"Three"}]}""";

        var note = ReviewNoteReader.Read(reply, Active, out _);

        Assert.Equal(["One", "Two", "Three"], note!.Suggestions.Select(suggestion => suggestion.Text));
    }

    [Fact]
    public void Read_ReturnsNullWithTheReason_WhenTheNoteIsMissing()
    {
        var note = ReviewNoteReader.Read("""{"suggestions":[]}""", Active, out var problem);

        Assert.Null(note);
        Assert.Equal("note needs a short text", problem);
    }

    [Fact]
    public void Read_ReturnsNullWithTheReason_WhenTheAnswerIsNotJson()
    {
        var note = ReviewNoteReader.Read("Everything worked.", Active, out var problem);

        Assert.Null(note);
        Assert.NotEqual(string.Empty, problem);
    }

    [Fact]
    public void Read_ReturnsNullWithTheReason_WhenTheReplyIsEmpty()
    {
        var note = ReviewNoteReader.Read("   ", Active, out var problem);

        Assert.Null(note);
        Assert.Equal("the reply is empty", problem);
    }
}
