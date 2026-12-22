using Grubbling.Executor;

namespace Grubbling.Mcp;

public sealed record McpDayPlanResult(string Status, string? HomeTimeZone, string? Message, McpDayPlan? Plan);
public sealed record McpDayPlan(
    string Day,
    DateTimeOffset MadeAt,
    bool IsStale,
    string Outlook,
    List<McpPlannedStep> PlannedSteps,
    List<McpPlanStrike> StruckSteps,
    List<McpPlanWatch> Watch);
public sealed record McpPlannedStep(
    string InstructionId,
    string EntityId,
    DateTimeOffset Start,
    DateTimeOffset End,
    decimal Value,
    string Reason);
public sealed record McpPlanStrike(string Summary, string Reason);
public sealed record McpPlanWatch(string EntityId, decimal? Below, decimal? Above, string Reason);

public sealed record McpInstructionsResult(
    string Status,
    string? HomeTimeZone,
    string? Message,
    List<McpInstruction> Instructions);
public sealed record McpInstruction(string Id, string Text, string Status);

public sealed record McpTimelineResult(
    string Status,
    string? HomeTimeZone,
    string? Message,
    string? StartDate,
    string? EndDate,
    int Limit,
    int TotalEvents,
    bool Truncated,
    List<McpTimelineEvent> Events);
public sealed record McpTimelineEvent(
    string Source,
    string Day,
    DateTimeOffset Time,
    string Type,
    string Title,
    string Why,
    string? EntityId,
    string? InstructionId,
    List<LogDetail> Details);

public sealed record McpReviewResult(string Status, string? HomeTimeZone, string? Message, McpReview? Review);
public sealed record McpReview(
    string Day,
    string Summary,
    string? Note,
    List<McpDeviation> Deviations);
public sealed record McpDeviation(string Kind, string Summary, string? InstructionId, string? EntityId, int? Count);

public sealed record McpAgentsResult(string Status, string? HomeTimeZone, string? Message, List<McpAgent> Agents);
public sealed record McpAgent(
    string Id,
    string Name,
    string Status,
    string Mission,
    string Schedule,
    List<string> EventKinds,
    List<string> Tools,
    DateTimeOffset CreatedUtc,
    int RunsLast30Days,
    McpAgentRun? LatestRun);
public sealed record McpAgentRun(DateTimeOffset StartedUtc, string Status, bool TestRun);

public sealed record McpMemoryResult(
    string Status,
    string? HomeTimeZone,
    string? Message,
    List<McpMemoryNote> Notes,
    List<McpSuggestion> PendingSuggestions);
public sealed record McpMemoryNote(string Id, string Text, string? EntityId, DateTimeOffset CreatedUtc);
public sealed record McpSuggestion(string Id, string Kind, string Text, string AgentName, DateTimeOffset CreatedUtc);
