using Grubbling.Settings;
using Grubbling.Storage;

namespace Grubbling.DayPlans;

// Keeps what the daily reviews taught about each adjustment, in adjustment-lessons.json. Register it as a singleton:
// the JsonFile inside holds the lock for the file.
public sealed class AdjustmentLessonStore(GrubblingSettings settings)
{
    const string FileName = "adjustment-lessons.json";

    // Few enough to read at a glance, and short enough that the day plan's input stays small.
    public const int MaxPerAdjustment = 6;

    public const int MaxLength = 200;

    readonly JsonFile<List<AdjustmentLessonBook>> file = new(Path.Combine(settings.DataDirectory, FileName));

    public Task<List<AdjustmentLessonBook>> LoadAsync(CancellationToken ct = default)
    {
        return file.LoadAsync(ct);
    }

    // The lessons of one adjustment, newest learned first. Empty when it has none.
    public async Task<List<AdjustmentLesson>> ListAsync(string instructionId, CancellationToken ct = default)
    {
        var books = await file.LoadAsync(ct);
        var book = books.FirstOrDefault(item => item.InstructionId == instructionId);
        if (book is null)
        {
            return [];
        }

        return book.Lessons.OrderByDescending(lesson => lesson.LearnedOn).ToList();
    }

    // The texts the day plan reads, by instruction id.
    public async Task<Dictionary<string, List<string>>> TextsAsync(CancellationToken ct = default)
    {
        var books = await file.LoadAsync(ct);
        return books.ToDictionary(
            book => book.InstructionId,
            book => book.Lessons.Select(lesson => lesson.Text).ToList());
    }

    // Saves what one review learned. Each adjustment in learned gets the day as its last day. The books of instructions
    // that are not in instructionIds any more are dropped here, so a deleted adjustment leaves nothing behind.
    public Task SaveDayAsync(
        DateOnly day,
        Dictionary<string, List<AdjustmentLesson>> learned,
        IReadOnlySet<string> instructionIds,
        CancellationToken ct = default)
    {
        return file.ChangeAsync(books =>
        {
            foreach (var (instructionId, lessons) in learned)
            {
                var book = BookOf(books, instructionId);
                book.Lessons = Kept(lessons);
                book.LastDay = day;
            }

            books.RemoveAll(book => !instructionIds.Contains(book.InstructionId));
        }, ct);
    }

    // False when the adjustment or the lesson is not there. The caller turns that into a 404.
    public async Task<bool> RemoveAsync(string instructionId, string lessonId, CancellationToken ct = default)
    {
        var removed = false;

        await file.ChangeAsync(books =>
        {
            var book = books.FirstOrDefault(item => item.InstructionId == instructionId);
            if (book is null)
            {
                return;
            }

            removed = book.Lessons.RemoveAll(lesson => lesson.Id == lessonId) > 0;
        }, ct);

        return removed;
    }

    static AdjustmentLessonBook BookOf(List<AdjustmentLessonBook> books, string instructionId)
    {
        var book = books.FirstOrDefault(item => item.InstructionId == instructionId);
        if (book is not null)
        {
            return book;
        }

        book = new AdjustmentLessonBook { InstructionId = instructionId };
        books.Add(book);
        return book;
    }

    // The limits hold here too, so a file can never hold more than the prompt asked for.
    static List<AdjustmentLesson> Kept(List<AdjustmentLesson> lessons)
    {
        return lessons
            .Take(MaxPerAdjustment)
            .Select(lesson => lesson with { Text = Cut(lesson.Text) })
            .ToList();
    }

    static string Cut(string text)
    {
        return text.Length <= MaxLength ? text : text[..MaxLength];
    }
}
