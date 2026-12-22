using Grubbling.Settings;
using Grubbling.Storage;

namespace Grubbling.Reviews;

// The daily reviews and the week summaries, kept in reviews.json. Every save folds the old days into weeks (see ReviewCompaction).
public sealed class DayReviewStore(GrubblingSettings settings)
{
    const string FileName = "reviews.json";

    // One JsonFile for the file, so its lock covers every write.
    readonly JsonFile<ReviewData> file = new(Path.Combine(settings.DataDirectory, FileName));

    public Task<ReviewData> LoadAsync(CancellationToken ct = default)
    {
        return file.LoadAsync(ct);
    }

    public async Task<bool> HasDayAsync(DateOnly day, CancellationToken ct = default)
    {
        var data = await file.LoadAsync(ct);
        return data.Days.Any(item => item.Day == day);
    }

    // The review of a day replaces any review of that day, then the old days are folded.
    public Task SaveDayAsync(DayReview review, DateOnly today, CancellationToken ct = default)
    {
        return file.ChangeAsync(data =>
        {
            data.Days.RemoveAll(item => item.Day == review.Day);
            data.Days.Add(review);
            data.Days.Sort((first, second) => first.Day.CompareTo(second.Day));
            ReviewCompaction.Fold(data, today);
        }, ct);
    }

    // Attaches the AI's note to a day that is kept. A day that was already folded has no review to attach it to, so nothing is written.
    public Task SetNoteAsync(DateOnly day, DailyNote note, CancellationToken ct = default)
    {
        return file.ChangeAsync(data =>
        {
            var index = data.Days.FindIndex(item => item.Day == day);
            if (index < 0)
            {
                return;
            }

            data.Days[index] = data.Days[index] with { AiNote = note.Note, AiSuggestions = note.Suggestions };
        }, ct);
    }
}
