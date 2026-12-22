using Grubbling.Executor;
using Grubbling.Timeline;
using Xunit;

namespace Grubbling.Tests.Timeline;

// The timeline as plain text: one line per event, the score on top, and a cap that keeps the newest events.
public sealed class TimelineTextTests
{
    static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");

    [Fact]
    public void Line_IsTimeTypeTitleWhyAndDetails()
    {
        var item = Event(LocalAt(6, 30), "action", "Turn on Floor heating", "Floor heat before the shower",
            new LogDetail("Service", "switch.turn_on"),
            new LogDetail("Target", "switch.floor_heat"));

        var text = TimelineText.Build(null, [item], Zone, TimelineText.CopyLimit);

        Assert.Equal(
            "06:30 [action] Turn on Floor heating — Floor heat before the shower (Service: switch.turn_on; Target: switch.floor_heat)",
            text);
    }

    [Fact]
    public void Line_HasNoBrackets_WhenThereAreNoDetails()
    {
        var item = Event(LocalAt(7, 5), "problem", "Warning", "The heater did not answer");

        var text = TimelineText.Build(null, [item], Zone, TimelineText.CopyLimit);

        Assert.Equal("07:05 [problem] Warning — The heater did not answer", text);
    }

    [Fact]
    public void TheScoreLine_GoesAtTheTop()
    {
        var item = Event(LocalAt(6, 30), "decision", "Planned Water heater", "1 run, next at Fri 06:30.");

        var text = TimelineText.Build("4 of 4 goals met · no problems", [item], Zone, TimelineText.CopyLimit);

        var lines = text.Split('\n');
        Assert.Equal("4 of 4 goals met · no problems", lines[0]);
        Assert.StartsWith("06:30 [decision]", lines[1]);
    }

    [Fact]
    public void ADayWithNoEvents_SaysSo()
    {
        var text = TimelineText.Build("1 of 1 goals met · no problems", [], Zone, TimelineText.CopyLimit);

        Assert.Equal("1 of 1 goals met · no problems\nNo events were recorded that day.", text);
    }

    [Fact]
    public void WhenTooLong_KeepsTheNewestEvents_AndSaysHowManyOlderOnesWereLeftOut()
    {
        var events = Enumerable.Range(0, 300)
            .Select(index => Event(LocalAt(index / 60, index % 60), "action", "Turn on Floor heating", "Floor heat before the shower"))
            .ToList();

        const int maxLength = 4000;
        var text = TimelineText.Build("Score line", events, Zone, maxLength);

        Assert.True(text.Length <= maxLength);
        var lines = text.Split('\n');
        var kept = lines.Count(line => line.Contains(" [action] "));
        Assert.Equal($"{300 - kept} older events were left out to keep this short.", lines[1]);
        Assert.Contains("04:59 [action]", text);
        Assert.DoesNotContain("00:00 [action]", text);
    }

    [Fact]
    public void WhenTooLong_TheScoreStaysOnTop()
    {
        var events = Enumerable.Range(0, 300)
            .Select(index => Event(LocalAt(index / 60, index % 60), "action", "Turn on Floor heating", "Floor heat before the shower"))
            .ToList();

        var text = TimelineText.Build("Score line", events, Zone, 4000);

        Assert.Equal("Score line", text.Split('\n')[0]);
    }

    [Fact]
    public void WhenItFits_EveryEventIsKept()
    {
        var events = new List<TimelineEvent>
        {
            Event(LocalAt(6, 30), "decision", "Planned Water heater", "1 run."),
            Event(LocalAt(6, 31), "action", "Turn on Water heater", "Floor heat.")
        };

        var text = TimelineText.Build(null, events, Zone, TimelineText.CopyLimit);

        Assert.Equal(2, text.Split('\n').Length);
    }

    // Local time on 6 November 2026, in the home's zone. Stockholm is one hour ahead of UTC in November.
    static DateTimeOffset LocalAt(int hour, int minute)
    {
        return new DateTimeOffset(2026, 11, 6, hour, minute, 0, TimeSpan.FromHours(1));
    }

    static TimelineEvent Event(DateTimeOffset time, string type, string title, string why, params LogDetail[] details)
    {
        return new TimelineEvent
        {
            TimeUtc = time,
            Type = type,
            Title = title,
            Why = why,
            Details = details.ToList(),
            Tint = TimelineTints.Neutral
        };
    }
}
