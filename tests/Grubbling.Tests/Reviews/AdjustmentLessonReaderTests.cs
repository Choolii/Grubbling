using Grubbling.DayPlans;
using Grubbling.Reviews;
using Xunit;

namespace Grubbling.Tests.Reviews;

// The AI's lessons, checked by code. An adjustment the AI leaves out is not in the result, so it keeps its lessons.
public sealed class AdjustmentLessonReaderTests
{
    static readonly DateOnly Today = new(2026, 11, 6);

    static readonly DateOnly LongAgo = new(2026, 11, 1);

    static readonly Dictionary<string, List<AdjustmentLesson>> Current = new()
    {
        ["abc12345"] = [new AdjustmentLesson("aaaa1111", "Cools slowly at night.", LongAgo)],
        ["def67890"] = []
    };

    [Fact]
    public void Read_GivesNewLessons_WithNewIdsAndTheDay()
    {
        var reply = """{"adjustments":[{"instructionId":"def67890","lessons":[{"id":null,"text":"The bedroom is over 20.5 °C in the afternoon."}]}]}""";

        var learned = AdjustmentLessonReader.Read(reply, Current, Today, out var problem);

        Assert.Equal(string.Empty, problem);
        var lesson = Assert.Single(learned!["def67890"]);
        Assert.Equal("The bedroom is over 20.5 °C in the afternoon.", lesson.Text);
        Assert.Equal(Today, lesson.LearnedOn);
        Assert.Equal(8, lesson.Id.Length);
    }

    [Fact]
    public void Read_KeepsTheIdAndTheDay_WhenTheTextIsTheSame()
    {
        var reply = """{"adjustments":[{"instructionId":"abc12345","lessons":[{"id":"aaaa1111","text":"Cools slowly at night."}]}]}""";

        var learned = AdjustmentLessonReader.Read(reply, Current, Today, out _);

        var lesson = Assert.Single(learned!["abc12345"]);
        Assert.Equal("aaaa1111", lesson.Id);
        Assert.Equal(LongAgo, lesson.LearnedOn);
    }

    [Fact]
    public void Read_KeepsTheId_ButGivesTheDay_WhenTheTextChanges()
    {
        var reply = """{"adjustments":[{"instructionId":"abc12345","lessons":[{"id":"aaaa1111","text":"Cools in about two hours."}]}]}""";

        var learned = AdjustmentLessonReader.Read(reply, Current, Today, out _);

        var lesson = Assert.Single(learned!["abc12345"]);
        Assert.Equal("aaaa1111", lesson.Id);
        Assert.Equal("Cools in about two hours.", lesson.Text);
        Assert.Equal(Today, lesson.LearnedOn);
    }

    [Fact]
    public void Read_GivesANewId_ToAnIdTheAiMadeUp()
    {
        var reply = """{"adjustments":[{"instructionId":"abc12345","lessons":[{"id":"zzzz9999","text":"New thing."}]}]}""";

        var learned = AdjustmentLessonReader.Read(reply, Current, Today, out _);

        var lesson = Assert.Single(learned!["abc12345"]);
        Assert.NotEqual("zzzz9999", lesson.Id);
        Assert.Equal(Today, lesson.LearnedOn);
    }

    [Fact]
    public void Read_IgnoresAnInstructionThatWasNotInTheInput()
    {
        var reply = """{"adjustments":[{"instructionId":"zzz99999","lessons":[{"id":null,"text":"Not one of ours."}]}]}""";

        var learned = AdjustmentLessonReader.Read(reply, Current, Today, out _);

        Assert.Empty(learned!);
    }

    [Fact]
    public void Read_LeavesOutAnAdjustmentTheAiDidNotAnswer()
    {
        var reply = """{"adjustments":[{"instructionId":"def67890","lessons":[{"id":null,"text":"One."}]}]}""";

        var learned = AdjustmentLessonReader.Read(reply, Current, Today, out _);

        Assert.DoesNotContain("abc12345", learned!.Keys);
    }

    [Fact]
    public void Read_KeepsAtMostSix_AndCutsEachTo200Characters()
    {
        var lessons = string.Join(",", Enumerable.Range(1, 7).Select(number => $"{{\"id\":null,\"text\":\"Lesson {number}.\"}}"));
        var reply = $$"""{"adjustments":[{"instructionId":"def67890","lessons":[{{lessons}}]}]}""";
        var longReply = $$"""{"adjustments":[{"instructionId":"abc12345","lessons":[{"id":null,"text":"{{new string('x', 300)}}"}]}]}""";

        var learned = AdjustmentLessonReader.Read(reply, Current, Today, out _);
        var longLearned = AdjustmentLessonReader.Read(longReply, Current, Today, out _);

        Assert.Equal(AdjustmentLessonStore.MaxPerAdjustment, learned!["def67890"].Count);
        Assert.Equal(AdjustmentLessonStore.MaxLength, Assert.Single(longLearned!["abc12345"]).Text.Length);
    }

    [Fact]
    public void Read_DropsEmptyAndRepeatedTexts()
    {
        var reply = """{"adjustments":[{"instructionId":"def67890","lessons":[{"id":null,"text":"  "},{"id":null,"text":"Same."},{"id":null,"text":" Same. "},null,{"id":null,"text":"Other."}]}]}""";

        var learned = AdjustmentLessonReader.Read(reply, Current, Today, out _);

        Assert.Equal(["Same.", "Other."], learned!["def67890"].Select(lesson => lesson.Text));
    }

    [Fact]
    public void Read_GivesAnEmptyList_WhenTheAiRemovesEveryLesson()
    {
        var reply = """{"adjustments":[{"instructionId":"abc12345","lessons":[]}]}""";

        var learned = AdjustmentLessonReader.Read(reply, Current, Today, out _);

        Assert.Empty(learned!["abc12345"]);
    }

    [Fact]
    public void Read_ReturnsNullWithTheReason_WhenTheAnswerIsNotJson()
    {
        var learned = AdjustmentLessonReader.Read("Nothing to add.", Current, Today, out var problem);

        Assert.Null(learned);
        Assert.NotEqual(string.Empty, problem);
    }

    [Fact]
    public void Read_ReturnsNullWithTheReason_WhenThereIsNoAdjustmentsList()
    {
        var learned = AdjustmentLessonReader.Read("""{"lessons":[]}""", Current, Today, out var problem);

        Assert.Null(learned);
        Assert.Equal("adjustments needs a list", problem);
    }

    [Fact]
    public void Read_ReturnsNullWithTheReason_WhenTheReplyIsEmpty()
    {
        var learned = AdjustmentLessonReader.Read("   ", Current, Today, out var problem);

        Assert.Null(learned);
        Assert.Equal("the reply is empty", problem);
    }
}
