using Grubbling.Planner;

namespace Grubbling.Timeline;

// The timeline as plain text, one line per event, for people to copy and for the AI to read. Pure.
public static class TimelineText
{
    // The copied text stays under this, so it still pastes well into a chat.
    public const int CopyLimit = 6000;

    // The share of the timeline the AI reads for a review, so its input stays small.
    public const int ReviewLimit = 4000;

    // The room kept for the note that says how many older events were left out. The note is shorter than this.
    const int NoteReserve = 100;

    const string NothingRecorded = "No events were recorded that day.";

    // The score line goes first, when there is one. A text over maxLength keeps its newest events and says how many older
    // ones were left out, because the end of the day is what explains how it ended.
    public static string Build(string? score, List<TimelineEvent> events, TimeZoneInfo zone, int maxLength)
    {
        var lines = events.Select(item => LineOf(item, zone)).ToList();
        if (lines.Count == 0)
        {
            return Join(score, [NothingRecorded]);
        }

        var whole = Join(score, lines);
        if (whole.Length <= maxLength)
        {
            return whole;
        }

        return Cut(score, lines, maxLength);
    }

    // "06:30 [action] Turn on Floor heating — Floor heat before the shower (Service: switch.turn_on; Target: switch.floor_heat)"
    static string LineOf(TimelineEvent item, TimeZoneInfo zone)
    {
        var line = $"{PlanText.Clock(item.TimeUtc, zone)} [{item.Type}] {item.Title} — {item.Why}";
        if (item.Details.Count == 0)
        {
            return line;
        }

        var pairs = item.Details.Select(detail => $"{detail.Label}: {detail.Value}");
        return $"{line} ({string.Join("; ", pairs)})";
    }

    // Takes the newest lines that fit, oldest of those first, under the note.
    static string Cut(string? score, List<string> lines, int maxLength)
    {
        var room = maxLength - NoteReserve - (score is null ? 0 : score.Length + 1);
        var kept = new List<string>();
        var used = 0;

        for (var index = lines.Count - 1; index >= 0; index--)
        {
            var size = lines[index].Length + 1;
            if (used + size > room)
            {
                break;
            }

            kept.Insert(0, lines[index]);
            used += size;
        }

        var left = lines.Count - kept.Count;
        var events = left == 1 ? "1 older event was" : $"{left} older events were";
        var note = $"{events} left out to keep this short.";
        return Join(score, [note, .. kept]);
    }

    static string Join(string? score, IEnumerable<string> lines)
    {
        var all = score is null ? lines : lines.Prepend(score);
        return string.Join("\n", all);
    }
}
