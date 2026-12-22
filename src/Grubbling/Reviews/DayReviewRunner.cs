using System.Globalization;
using Microsoft.Extensions.Logging;
using Grubbling.Agents;
using Grubbling.Executor;
using Grubbling.Rules;
using Grubbling.Timeline;

namespace Grubbling.Reviews;

// Makes the daily reviews. The review of yesterday is made once, on the first planner pass after 01:00 local time. The
// facts are saved first, then the AI writes its note and the adjustments' lessons, so a slow or failed AI call never loses the facts.
// Transient: it holds the AI writers, which hold the typed HTTP client.
public sealed class DayReviewRunner(
    DayReviewStore store,
    DayReviewBuilder builder,
    ReviewNoteWriter notes,
    AdjustmentLessonWriter lessons,
    AdjustmentTemperatures deviceTemperatures,
    InstructionStore instructions,
    TimelineReader timeline,
    AgentEvents events,
    TimeProvider timeProvider,
    ILogger<DayReviewRunner> logger)
{
    // Called at the end of every planner pass, so no timer is needed. Only yesterday is made by itself. After a restart a
    // missing yesterday is still made, but older missing days are not filled in.
    public async Task RunDueAsync(TimeZoneInfo zone, CancellationToken ct)
    {
        var nowUtc = timeProvider.GetUtcNow();
        if (!ReviewClock.IsDue(TimeZoneInfo.ConvertTime(nowUtc, zone)))
        {
            return;
        }

        var yesterday = ReviewClock.LocalDay(nowUtc, zone).AddDays(-1);
        if (await store.HasDayAsync(yesterday, ct))
        {
            return;
        }

        await MakeAsync(yesterday, zone, nowUtc, remade: false, ct);
    }

    // Makes the review of one day again, replacing the old one. The "Make it now" button and the tests use this.
    public Task<DayReview> RemakeAsync(DateOnly day, TimeZoneInfo zone, CancellationToken ct)
    {
        return MakeAsync(day, zone, timeProvider.GetUtcNow(), remade: true, ct);
    }

    async Task<DayReview> MakeAsync(DateOnly day, TimeZoneInfo zone, DateTimeOffset nowUtc, bool remade, CancellationToken ct)
    {
        var review = await builder.BuildAsync(day, zone, nowUtc, ct);
        await store.SaveDayAsync(review, ReviewClock.LocalDay(nowUtc, zone), ct);

        var data = await store.LoadAsync(ct);
        var active = (await instructions.ListAsync(ct))
            .Where(instruction => instruction.Status == InstructionStatus.Active)
            .ToList();

        var text = await TimelineForNoteAsync(day, zone, ct);
        var note = await notes.WriteAsync(day, ReviewNoteInput.Make(review, text, data, active), ct);
        if (note is not null)
        {
            await store.SetNoteAsync(day, note, ct);
            review = review with { AiNote = note.Note, AiSuggestions = note.Suggestions };
        }

        // The lessons come from the same timeline and note. They are extra, so a failure is only logged, and the review
        // still gets its ReviewDone below. The device temperatures are read here, once, for the same day.
        var temperatures = await deviceTemperatures.ReadAsync(active, day, zone, ct);
        await SafeRun.RunAsync(() => lessons.WriteAsync(review, text, temperatures, remade, ct), logger, LogLevel.Warning, ct,
            "The lessons of {Day} could not be written. The review is kept without them.", day);

        // The review is done with or without an AI note, and an agent can read it either way.
        events.Publish(GrubblingEventKinds.ReviewDone, $"The review of {day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)} is saved.");
        return review;
    }

    // The day's events as plain text, so the AI can see the decisions and their reasons. The review itself is left out,
    // because the AI is the one writing it.
    async Task<string> TimelineForNoteAsync(DateOnly day, TimeZoneInfo zone, CancellationToken ct)
    {
        var timelineDay = await timeline.ReadAsync(day, zone, ct);
        var shown = timelineDay.Events.Where(item => item.Type != TimelineTypes.Review).ToList();
        return TimelineText.Build(null, shown, zone, TimelineText.ReviewLimit);
    }
}
