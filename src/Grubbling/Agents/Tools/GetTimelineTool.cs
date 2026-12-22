using System.Globalization;
using System.Text.Json;
using Grubbling.Reviews;
using Grubbling.Timeline;

namespace Grubbling.Agents;

// One day of the timeline as text. Events about devices outside the scope are left out. Events about the home as a whole stay.
public sealed class GetTimelineTool(TimelineReader reader, TimeProvider timeProvider) : IAgentTool
{
    const string DayFormat = "yyyy-MM-dd";

    public string Name => "get_timeline";

    public string Description => "Get one day of the timeline as text. Today when no day is given.";

    public string Level => AgentToolLevels.Read;

    public JsonElement Parameters { get; } = AgentSchema.Parse("""
        {
          "type": "object",
          "properties": {
            "day": { "type": "string", "description": "yyyy-MM-dd" }
          }
        }
        """);

    public async Task<string> RunAsync(JsonElement arguments, AgentToolContext context, CancellationToken ct)
    {
        var today = ReviewClock.LocalDay(timeProvider.GetUtcNow(), context.Zone);
        var dayText = AgentArguments.Text(arguments, "day");

        var day = today;
        if (!string.IsNullOrWhiteSpace(dayText)
            && !DateOnly.TryParseExact(dayText, DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out day))
        {
            return AgentAnswer.Error("day must be a date such as 2026-11-09.");
        }

        var timeline = await reader.ReadAsync(day, context.Zone, ct);
        var events = timeline.Events
            .Where(item => item.EntityId is null || context.Covers(item.EntityId))
            .ToList();

        return TimelineText.Build(timeline.Score, events, context.Zone, TimelineText.ReviewLimit);
    }
}
