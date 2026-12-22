using Grubbling.Agents;
using Grubbling.Executor;

namespace Grubbling.Timeline;

// The agents' runs as timeline events, one for each finished run that was not a test. A failed run is a problem, and the
// rest are information. The notes an agent wrote come from the action log (see TimelineLogEvents).
public static class TimelineAgentEvents
{
    // The part of the summary the timeline shows.
    public const int SummaryLength = 200;

    public static List<TimelineEvent> From(IEnumerable<AgentRun> runs)
    {
        return runs
            .Where(run => !run.TestRun)
            .Select(Of)
            .ToList();
    }

    static TimelineEvent Of(AgentRun run)
    {
        var details = new List<LogDetail> { new("Trigger", run.Trigger) };

        if (run.Status == AgentRunStatus.Failed)
        {
            return new TimelineEvent
            {
                TimeUtc = run.FinishedUtc,
                Type = TimelineTypes.Problem,
                Title = $"Agent {run.AgentName} failed",
                Why = run.Problem ?? "The run failed.",
                Details = details,
                Tint = TimelineTints.Bad
            };
        }

        return new TimelineEvent
        {
            TimeUtc = run.FinishedUtc,
            Type = TimelineTypes.Info,
            Title = $"Agent {run.AgentName} ran",
            Why = FirstPart(run.Summary),
            Details = details,
            Tint = TimelineTints.Info
        };
    }

    static string FirstPart(string summary)
    {
        if (string.IsNullOrWhiteSpace(summary))
        {
            return "The agent wrote no summary.";
        }

        var text = PlainText(summary);
        if (text.Length <= SummaryLength)
        {
            return text;
        }

        return CutAtWord(text) + "…";
    }

    // The AI writes its summary in Markdown. The timeline shows one line of plain text, so the bold marks and line breaks go.
    static string PlainText(string summary)
    {
        var withoutBold = summary.Replace("**", "", StringComparison.Ordinal);
        var words = withoutBold.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return string.Join(' ', words);
    }

    // The text cut at the last whole word that fits, so the line does not end in half a word.
    static string CutAtWord(string text)
    {
        var cut = text[..SummaryLength];
        var lastSpace = cut.LastIndexOf(' ');
        if (lastSpace <= 0)
        {
            return cut;
        }

        return cut[..lastSpace].TrimEnd(',', ';', ':');
    }
}
