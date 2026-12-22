using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using ModelContextProtocol.Server;
using Grubbling.Agents;
using Grubbling.DayPlans;
using Grubbling.HomeModel;
using Grubbling.Reviews;
using Grubbling.Rules;
using Grubbling.Timeline;

namespace Grubbling.Mcp;

[McpServerToolType]
public sealed class GrubblingMcpTools
{
    const string DateFormat = "yyyy-MM-dd";
    const int MaxTimelineDays = 31;
    const int DefaultTimelineLimit = 100;
    const int MaxTimelineLimit = 500;
    const int RunWindowDays = 30;

    static readonly string[] InstructionStatuses =
    [
        InstructionStatus.NeedsInfo,
        InstructionStatus.Invalid,
        InstructionStatus.Ready,
        InstructionStatus.Active,
        InstructionStatus.Paused
    ];

    static readonly string[] AgentStatuses = [AgentStatus.Active, AgentStatus.Paused];

    [McpServerTool(Name = "get_price_curve", ReadOnly = true)]
    [Description("Read published electricity price intervals and forecasts for a local date range. Forecast units can differ from published prices.")]
    public static async Task<string> GetPriceCurveAsync(
        GetPriceCurveTool tool,
        HomeClock clock,
        [Description("First local date, yyyy-MM-dd. Defaults to today.")] string? start_date = null,
        [Description("Last local date, yyyy-MM-dd. Defaults to tomorrow or the selected start date.")] string? end_date = null,
        [Description("native or hour. Defaults to native.")] string? granularity = null,
        CancellationToken cancellationToken = default)
    {
        var zone = await clock.TryZoneAsync(cancellationToken);
        if (zone is null)
        {
            return AgentAnswer.Error("Home Assistant's time zone is not available.");
        }

        var arguments = JsonSerializer.SerializeToElement(new { start_date, end_date, granularity });
        var context = new AgentToolContext(new Agent(), zone, "mcp", false, new());
        return await tool.RunAsync(arguments, context, cancellationToken);
    }

    [McpServerTool(Name = "get_day_plan", ReadOnly = true, UseStructuredContent = true)]
    [Description("Returns the latest saved day plan. Its planned steps are Grubbling's intended changes, not recorded events.")]
    public static async Task<McpDayPlanResult> GetDayPlanAsync(
        DayPlanStore store,
        HomeClock clock,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var zone = await clock.TryZoneAsync(cancellationToken);
        if (zone is null)
        {
            return new("time_zone_unavailable", null, "Home Assistant's time zone is not available.", null);
        }

        var plan = await store.LoadAsync(cancellationToken);
        if (plan is null)
        {
            return new("missing_data", zone.Id, "No day plan has been made yet.", null);
        }

        var today = ReviewClock.LocalDay(timeProvider.GetUtcNow(), zone);
        return new(
            "ok",
            zone.Id,
            null,
            new McpDayPlan(
                plan.Day.ToString(DateFormat, CultureInfo.InvariantCulture),
                TimeZoneInfo.ConvertTime(plan.MadeAtUtc, zone),
                plan.Day < today,
                plan.Outlook,
                plan.Steps.Select(step => new McpPlannedStep(
                    step.InstructionId,
                    step.EntityId,
                    TimeZoneInfo.ConvertTime(step.StartUtc, zone),
                    TimeZoneInfo.ConvertTime(step.EndUtc, zone),
                    step.Value,
                    step.Reason)).ToList(),
                plan.Struck.Select(step => new McpPlanStrike(step.Summary, step.Reason)).ToList(),
                plan.Watch.Select(item => new McpPlanWatch(item.EntityId, item.Below, item.Above, item.Reason)).ToList()));
    }

    [McpServerTool(Name = "list_instructions", ReadOnly = true, UseStructuredContent = true)]
    [Description("Lists Grubbling instructions by stable instruction ID, text, and status. Does not change instructions.")]
    public static async Task<McpInstructionsResult> ListInstructionsAsync(
        InstructionStore store,
        HomeClock clock,
        [Description("Optional exact status: needs_info, invalid, ready, active, or paused.")] string? status = null,
        CancellationToken cancellationToken = default)
    {
        if (status is not null && !InstructionStatuses.Contains(status, StringComparer.Ordinal))
        {
            return new(
                "invalid_input",
                clock.KnownZone()?.Id,
                "status must be one of: needs_info, invalid, ready, active, paused.",
                []);
        }

        var all = await store.ListAsync(cancellationToken);
        var matching = all
            .Where(instruction => status is null || instruction.Status == status)
            .Select(instruction => new McpInstruction(instruction.Id, instruction.Text, instruction.Status))
            .ToList();

        return matching.Count == 0
            ? new("missing_data", clock.KnownZone()?.Id, "No matching instructions were found.", matching)
            : new("ok", clock.KnownZone()?.Id, null, matching);
    }

    [McpServerTool(Name = "get_timeline", ReadOnly = true, UseStructuredContent = true)]
    [Description("Returns recorded runs, skips, manual changes, and other timeline events for up to 31 local days. These are events Grubbling recorded, not planned steps.")]
    public static async Task<McpTimelineResult> GetTimelineAsync(
        TimelineReader reader,
        HomeClock clock,
        TimeProvider timeProvider,
        [Description("First local date, inclusive, in yyyy-MM-dd format. Omit to use today.")]
        string? start_date = null,
        [Description("Last local date, inclusive, in yyyy-MM-dd format. Omit to use the first date.")]
        string? end_date = null,
        [Description("Optional exact Home Assistant entity_id. Home-wide events without an entity remain included.")] string? entity_id = null,
        [Description("Maximum returned events (1-500, default 100).")] int? limit = null,
        CancellationToken cancellationToken = default)
    {
        var resultLimit = limit ?? DefaultTimelineLimit;
        if (resultLimit is < 1 or > MaxTimelineLimit)
        {
            return TimelineFailure("invalid_input", null, "limit must be between 1 and 500.", resultLimit);
        }

        if (!ValidEntityId(entity_id))
        {
            return TimelineFailure("invalid_input", null, "entity_id must be a non-empty value of at most 255 characters.", resultLimit);
        }

        if (!TryDate(start_date, out var requestedStart) || !TryDate(end_date, out var requestedEnd))
        {
            return TimelineFailure("invalid_input", null, "Dates must use yyyy-MM-dd.", resultLimit);
        }

        var zone = await clock.TryZoneAsync(cancellationToken);
        if (zone is null)
        {
            return TimelineFailure("time_zone_unavailable", null, "Home Assistant's time zone is not available.", resultLimit);
        }

        var today = ReviewClock.LocalDay(timeProvider.GetUtcNow(), zone);
        var start = requestedStart ?? requestedEnd ?? today;
        var end = requestedEnd ?? start;
        if (end < start)
        {
            return TimelineFailure("invalid_input", zone.Id, "end_date must be on or after start_date.", resultLimit);
        }

        var dayCount = end.DayNumber - start.DayNumber + 1;
        if (dayCount > MaxTimelineDays)
        {
            return TimelineFailure("invalid_input", zone.Id, "The date range cannot exceed 31 days.", resultLimit);
        }

        var events = new List<(DateOnly Day, TimelineEvent Event)>();
        for (var offset = 0; offset < dayCount; offset++)
        {
            var day = start.AddDays(offset);
            var timeline = await reader.ReadAsync(day, zone, cancellationToken);
            events.AddRange(timeline.Events
                .Where(item => entity_id is null || item.EntityId is null || item.EntityId == entity_id)
                .Select(item => (day, item)));
        }

        var ordered = events.OrderBy(item => item.Event.TimeUtc).ToList();
        var truncated = ordered.Count > resultLimit;
        var returned = ordered
            .TakeLast(resultLimit)
            .Select(item => new McpTimelineEvent(
                "recorded_event",
                item.Day.ToString(DateFormat, CultureInfo.InvariantCulture),
                TimeZoneInfo.ConvertTime(item.Event.TimeUtc, zone),
                item.Event.Type,
                item.Event.Title,
                item.Event.Why,
                item.Event.EntityId,
                item.Event.InstructionId,
                item.Event.Details))
            .ToList();

        return new(
            ordered.Count == 0 ? "missing_data" : "ok",
            zone.Id,
            ordered.Count == 0 ? "No events were recorded in this period." : null,
            start.ToString(DateFormat, CultureInfo.InvariantCulture),
            end.ToString(DateFormat, CultureInfo.InvariantCulture),
            resultLimit,
            ordered.Count,
            truncated,
            returned);
    }

    [McpServerTool(Name = "get_latest_review", ReadOnly = true, UseStructuredContent = true)]
    [Description("Returns the newest saved daily review, its summary, and deviations Grubbling detected.")]
    public static async Task<McpReviewResult> GetLatestReviewAsync(
        DayReviewStore store,
        HomeClock clock,
        CancellationToken cancellationToken)
    {
        var zone = await clock.TryZoneAsync(cancellationToken);
        if (zone is null)
        {
            return new("time_zone_unavailable", null, "Home Assistant's time zone is not available.", null);
        }

        var review = (await store.LoadAsync(cancellationToken)).Days
            .OrderByDescending(item => item.Day)
            .FirstOrDefault();
        if (review is null)
        {
            return new("missing_data", zone.Id, "No daily review has been saved yet.", null);
        }

        var deviations = new List<McpDeviation>();
        deviations.AddRange(review.Goals
            .Where(goal => !goal.Met)
            .Select(goal => new McpDeviation(
                "goal_not_met",
                $"Goal missed: {goal.RanHours} of {goal.NeededHours} hours ran.",
                goal.InstructionId,
                goal.EntityId,
                null)));
        deviations.AddRange(review.Rules
            .Where(rule => rule.Missed)
            .Select(rule => new McpDeviation("rule_missed", rule.Summary ?? "A rule run was missed.", rule.InstructionId, null, null)));
        deviations.AddRange(review.Problems
            .Select(problem => new McpDeviation("problem", problem.Text, null, null, problem.Count)));
        deviations.AddRange(review.LongRuns
            .Select(run => new McpDeviation("long_run", $"Device ran for {run.Minutes} minutes.", null, run.EntityId, null)));

        return new(
            "ok",
            zone.Id,
            null,
            new McpReview(
                review.Day.ToString(DateFormat, CultureInfo.InvariantCulture),
                review.Score,
                review.AiNote,
                deviations));
    }

    [McpServerTool(Name = "list_agents", ReadOnly = true, UseStructuredContent = true)]
    [Description("Lists the user's agents with their mission, schedule, event kinds, tools, and newest run. Does not change agents.")]
    public static async Task<McpAgentsResult> ListAgentsAsync(
        AgentStore agents,
        AgentRunStore runs,
        HomeClock clock,
        TimeProvider timeProvider,
        [Description("Optional exact status: active or paused.")] string? status = null,
        CancellationToken cancellationToken = default)
    {
        var zoneId = clock.KnownZone()?.Id;
        if (status is not null && !AgentStatuses.Contains(status, StringComparer.Ordinal))
        {
            return new("invalid_input", zoneId, "status must be one of: active, paused.", []);
        }

        var since = timeProvider.GetUtcNow().AddDays(-RunWindowDays);
        var matching = (await agents.ListAsync(cancellationToken))
            .Where(agent => status is null || agent.Status == status)
            .ToList();

        var views = new List<McpAgent>();
        foreach (var agent in matching)
        {
            var agentRuns = await runs.ListAsync(agent.Id, cancellationToken);
            views.Add(AgentView(agent, agentRuns, since));
        }

        return views.Count == 0
            ? new("missing_data", zoneId, "No matching agents were found.", views)
            : new("ok", zoneId, null, views);
    }

    [McpServerTool(Name = "get_memory", ReadOnly = true, UseStructuredContent = true)]
    [Description("Returns the home's memory notes, newest first, and the agents' suggestions still waiting for an answer. Does not change them.")]
    public static async Task<McpMemoryResult> GetMemoryAsync(
        HomeStore home,
        AgentSuggestionStore suggestions,
        HomeClock clock,
        CancellationToken cancellationToken)
    {
        var data = await home.LoadAsync(cancellationToken);
        var notes = data.Notes
            .OrderByDescending(note => note.CreatedUtc)
            .Select(note => new McpMemoryNote(note.Id, note.Text, note.EntityId, note.CreatedUtc))
            .ToList();

        var waiting = (await suggestions.ListAsync(cancellationToken))
            .Where(item => item.Status == AgentSuggestionStatus.Open)
            .OrderByDescending(item => item.CreatedUtc)
            .Select(item => new McpSuggestion(item.Id, item.Kind, item.Text, item.AgentName, item.CreatedUtc))
            .ToList();

        var zoneId = clock.KnownZone()?.Id;
        return notes.Count == 0 && waiting.Count == 0
            ? new("missing_data", zoneId, "No memory notes or waiting suggestions were found.", notes, waiting)
            : new("ok", zoneId, null, notes, waiting);
    }

    static McpAgent AgentView(Agent agent, List<AgentRun> agentRuns, DateTimeOffset since)
    {
        var latest = agentRuns.FirstOrDefault();
        return new McpAgent(
            agent.Id,
            agent.Name,
            agent.Status,
            McpAgentText.Mission(agent.Mission),
            McpAgentText.ScheduleText(agent),
            agent.Events.Select(item => item.Kind).Distinct().ToList(),
            agent.Tools,
            agent.CreatedUtc,
            agentRuns.Count(run => run.StartedUtc >= since),
            latest is null ? null : new McpAgentRun(latest.StartedUtc, latest.Status, latest.TestRun));
    }

    static bool TryDate(string? text, out DateOnly? date)
    {
        date = null;
        if (text is null || text.Length == 0)
        {
            return true;
        }

        if (!DateOnly.TryParseExact(text, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            return false;
        }

        date = parsed;
        return true;
    }

    static bool ValidEntityId(string? entityId)
    {
        return string.IsNullOrEmpty(entityId) || (!string.IsNullOrWhiteSpace(entityId) && entityId.Length <= 255);
    }

    static McpTimelineResult TimelineFailure(string status, string? zone, string message, int limit)
    {
        return new(status, zone, message, null, null, limit, 0, false, []);
    }
}
