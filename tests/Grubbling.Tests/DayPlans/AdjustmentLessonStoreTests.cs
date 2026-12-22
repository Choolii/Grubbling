using Grubbling.DayPlans;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.DayPlans;

// The lessons of each adjustment, kept in adjustment-lessons.json. The limits and the cleanup hold in the store itself.
public sealed class AdjustmentLessonStoreTests
{
    static readonly DateOnly Day = new(2026, 11, 5);

    [Fact]
    public async Task ListAsync_GivesTheNewestLessonFirst()
    {
        using var folder = new TempDirectory();
        var store = new AdjustmentLessonStore(TestSettings.For(folder.Folder));
        var learned = new Dictionary<string, List<AdjustmentLesson>>
        {
            ["abc12345"] =
            [
                Lesson("aaaa1111", "Cools slowly at night.", new DateOnly(2026, 11, 4)),
                Lesson("bbbb2222", "Over 20.5 in the afternoon.", Day)
            ]
        };

        await store.SaveDayAsync(Day, learned, Ids("abc12345"));

        var listed = await store.ListAsync("abc12345");
        Assert.Equal(["bbbb2222", "aaaa1111"], listed.Select(lesson => lesson.Id));
    }

    [Fact]
    public async Task TextsAsync_GivesTheTextsByInstructionId()
    {
        using var folder = new TempDirectory();
        var store = new AdjustmentLessonStore(TestSettings.For(folder.Folder));
        await store.SaveDayAsync(Day, new Dictionary<string, List<AdjustmentLesson>>
        {
            ["abc12345"] = [Lesson("aaaa1111", "Cools slowly at night.", Day)]
        }, Ids("abc12345"));

        var texts = await store.TextsAsync();

        Assert.Equal(["Cools slowly at night."], texts["abc12345"]);
    }

    [Fact]
    public async Task SaveDayAsync_KeepsAtMostSixLessons()
    {
        using var folder = new TempDirectory();
        var store = new AdjustmentLessonStore(TestSettings.For(folder.Folder));
        var eight = Enumerable.Range(1, 8)
            .Select(number => Lesson($"id{number:D6}", $"Lesson {number}.", Day))
            .ToList();

        await store.SaveDayAsync(Day, new Dictionary<string, List<AdjustmentLesson>> { ["abc12345"] = eight }, Ids("abc12345"));

        var listed = await store.ListAsync("abc12345");
        Assert.Equal(AdjustmentLessonStore.MaxPerAdjustment, listed.Count);
    }

    [Fact]
    public async Task SaveDayAsync_CutsEachLessonTo200Characters()
    {
        using var folder = new TempDirectory();
        var store = new AdjustmentLessonStore(TestSettings.For(folder.Folder));
        var longLesson = Lesson("aaaa1111", new string('x', 300), Day);

        await store.SaveDayAsync(Day, new Dictionary<string, List<AdjustmentLesson>> { ["abc12345"] = [longLesson] }, Ids("abc12345"));

        var kept = Assert.Single(await store.ListAsync("abc12345"));
        Assert.Equal(AdjustmentLessonStore.MaxLength, kept.Text.Length);
    }

    [Fact]
    public async Task SaveDayAsync_RecordsTheDay_AsTheLastDayLearned()
    {
        using var folder = new TempDirectory();
        var store = new AdjustmentLessonStore(TestSettings.For(folder.Folder));

        await store.SaveDayAsync(Day, new Dictionary<string, List<AdjustmentLesson>> { ["abc12345"] = [] }, Ids("abc12345"));

        var book = Assert.Single(await store.LoadAsync());
        Assert.Equal(Day, book.LastDay);
    }

    // A deleted adjustment leaves no lessons behind. The cleanup runs when the writer saves, not when the instruction is deleted.
    [Fact]
    public async Task SaveDayAsync_DropsTheLessonsOfAnInstructionThatIsGone()
    {
        using var folder = new TempDirectory();
        var store = new AdjustmentLessonStore(TestSettings.For(folder.Folder));
        await store.SaveDayAsync(Day, new Dictionary<string, List<AdjustmentLesson>>
        {
            ["abc12345"] = [Lesson("aaaa1111", "Kept.", Day)],
            ["def67890"] = [Lesson("bbbb2222", "Gone soon.", Day)]
        }, Ids("abc12345", "def67890"));

        await store.SaveDayAsync(Day, new Dictionary<string, List<AdjustmentLesson>> { ["abc12345"] = [] }, Ids("abc12345"));

        Assert.Equal(["abc12345"], (await store.LoadAsync()).Select(book => book.InstructionId));
    }

    [Fact]
    public async Task RemoveAsync_RemovesOneLesson()
    {
        using var folder = new TempDirectory();
        var store = new AdjustmentLessonStore(TestSettings.For(folder.Folder));
        await store.SaveDayAsync(Day, new Dictionary<string, List<AdjustmentLesson>>
        {
            ["abc12345"] = [Lesson("aaaa1111", "First.", Day), Lesson("bbbb2222", "Second.", Day)]
        }, Ids("abc12345"));

        var removed = await store.RemoveAsync("abc12345", "aaaa1111");

        Assert.True(removed);
        Assert.Equal(["bbbb2222"], (await store.ListAsync("abc12345")).Select(lesson => lesson.Id));
    }

    [Fact]
    public async Task RemoveAsync_IsFalse_ForAnUnknownLesson()
    {
        using var folder = new TempDirectory();
        var store = new AdjustmentLessonStore(TestSettings.For(folder.Folder));

        var removed = await store.RemoveAsync("abc12345", "zzzz9999");

        Assert.False(removed);
    }

    static AdjustmentLesson Lesson(string id, string text, DateOnly learnedOn)
    {
        return new AdjustmentLesson(id, text, learnedOn);
    }

    static HashSet<string> Ids(params string[] ids)
    {
        return ids.ToHashSet();
    }
}
